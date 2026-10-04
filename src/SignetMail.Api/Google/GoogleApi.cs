using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Google;

/// <summary>Napaka Google API-ja (koda HTTP in kratko sporočilo; brez občutljivih podatkov).</summary>
public sealed class GoogleApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Minimalen odjemalec Google API-jev s servisnim računom (domain-wide delegation) — brez dodatnih paketov.
/// Žeton se pridobi z JWT-bearer tokom (RS256), predpomni se do izteka za par (scope, subject).
/// </summary>
public sealed class GoogleApi
{
    public const string HttpClientName = "google";
    private const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    public const string ScopeUsers = "https://www.googleapis.com/auth/admin.directory.user.readonly";
    public const string ScopeGroups = "https://www.googleapis.com/auth/admin.directory.group.readonly";
    public const string ScopeGroupMembers = "https://www.googleapis.com/auth/admin.directory.group.member.readonly";
    public const string ScopeGmailSettings = "https://www.googleapis.com/auth/gmail.settings.basic";

    private readonly IHttpClientFactory _http;
    private readonly IOptions<SignetMailOptions> _options;
    private readonly TimeProvider _time;
    private readonly Lazy<ServiceAccount> _account;
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> _tokens = new();
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    /// <summary>Čakanje med ponovitvami ob 429/5xx; v testih nastavljeno na 0.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public GoogleApi(IHttpClientFactory http, IOptions<SignetMailOptions> options, TimeProvider time)
    {
        _http = http;
        _options = options;
        _time = time;
        _account = new Lazy<ServiceAccount>(() => ServiceAccount.Load(options.Value.Google));
    }

    public string AdminEmail
    {
        get
        {
            var admin = _options.Value.Google.AdminEmail;
            return string.IsNullOrWhiteSpace(admin)
                ? throw new InvalidOperationException("Nastavi SignetMail:Google:AdminEmail (super admin, ki ga servisni račun predstavlja).")
                : admin.Trim();
        }
    }

    public async Task<JsonNode> GetAsync(string url, string scopes, string subject, CancellationToken ct) =>
        await SendAsync(HttpMethod.Get, url, null, scopes, subject, ct);

    public async Task<JsonNode> SendAsync(HttpMethod method, string url, JsonNode? body, string scopes, string subject, CancellationToken ct)
    {
        var token = await GetTokenAsync(scopes, subject, ct);
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await _http.CreateClient(HttpClientName).SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text) ?? new JsonObject();
            }

            var transient = response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway;
            if (transient && attempt < 3)
            {
                if (RetryDelay > TimeSpan.Zero)
                {
                    await Task.Delay(RetryDelay * attempt, ct);
                }

                continue;
            }

            throw new GoogleApiException(response.StatusCode, DescribeError(response.StatusCode, text));
        }
    }

    private static string DescribeError(HttpStatusCode status, string body)
    {
        string? message = null;
        try
        {
            message = JsonNode.Parse(body)?["error"] is { } e
                ? (e is JsonValue ? e.ToString() : e["message"]?.ToString())
                : null;
        }
        catch (JsonException)
        {
            // Odgovor ni JSON — uporabimo samo kodo.
        }

        message = message is { Length: > 200 } ? message[..200] : message;
        return $"Google API: {(int)status} {message}".TrimEnd();
    }

    private async Task<string> GetTokenAsync(string scopes, string subject, CancellationToken ct)
    {
        var key = scopes + "|" + subject.ToLowerInvariant();
        await _tokenLock.WaitAsync(ct);
        try
        {
            var now = _time.GetUtcNow();
            if (_tokens.TryGetValue(key, out var cached) && cached.Expires > now.AddMinutes(1))
            {
                return cached.Token;
            }

            var account = _account.Value;
            var assertion = account.SignAssertion(scopes, subject, now);
            using var request = new HttpRequestMessage(HttpMethod.Post, account.TokenUri)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion,
                }),
            };
            using var response = await _http.CreateClient(HttpClientName).SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                // Tipične napake: unauthorized_client (domain-wide delegation ni odobren za te scope-e), invalid_grant (napačen subject).
                throw new GoogleApiException(response.StatusCode, "Google token: " + DescribeTokenError(text));
            }

            var json = JsonNode.Parse(text)!;
            var token = json["access_token"]?.ToString() ?? throw new GoogleApiException(response.StatusCode, "Google token: odgovor brez access_token.");
            var lifetime = json["expires_in"]?.GetValue<int>() ?? 3600;
            _tokens[key] = (token, now.AddSeconds(lifetime));
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static string DescribeTokenError(string body)
    {
        try
        {
            var json = JsonNode.Parse(body);
            return $"{json?["error"]} {json?["error_description"]}".Trim();
        }
        catch (JsonException)
        {
            return "neznana napaka";
        }
    }

    private sealed class ServiceAccount
    {
        private readonly string _clientEmail;
        private readonly RSA _rsa;

        private ServiceAccount(string clientEmail, RSA rsa, string tokenUri)
        {
            _clientEmail = clientEmail;
            _rsa = rsa;
            TokenUri = tokenUri;
        }

        public string TokenUri { get; }

        public static ServiceAccount Load(GoogleOptions options)
        {
            var json = !string.IsNullOrWhiteSpace(options.ServiceAccountKeyJson)
                ? options.ServiceAccountKeyJson
                : !string.IsNullOrWhiteSpace(options.ServiceAccountKeyFile)
                    ? File.ReadAllText(options.ServiceAccountKeyFile)
                    : throw new InvalidOperationException("Nastavi SignetMail:Google:ServiceAccountKeyFile (ali ServiceAccountKeyJson).");

            var node = JsonNode.Parse(json) ?? throw new InvalidOperationException("Ključ servisnega računa ni veljaven JSON.");
            var email = node["client_email"]?.ToString();
            var pem = node["private_key"]?.ToString();
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(pem))
            {
                throw new InvalidOperationException("Ključ servisnega računa nima polj client_email in private_key.");
            }

            var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            var tokenUri = node["token_uri"]?.ToString();
            return new ServiceAccount(email, rsa, string.IsNullOrWhiteSpace(tokenUri) ? DefaultTokenUri : tokenUri);
        }

        public string SignAssertion(string scopes, string subject, DateTimeOffset now)
        {
            var header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
            var payload = new JsonObject
            {
                ["iss"] = _clientEmail,
                ["sub"] = subject,
                ["scope"] = scopes,
                ["aud"] = TokenUri,
                ["iat"] = now.ToUnixTimeSeconds(),
                ["exp"] = now.AddMinutes(55).ToUnixTimeSeconds(),
            };
            var signingInput = header + "." + Base64Url(Encoding.UTF8.GetBytes(payload.ToJsonString()));
            var signature = _rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return signingInput + "." + Base64Url(signature);
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
