using System.Net.Http.Json;
using System.Text.Json;
using SignetMail.Core.Models;

namespace SignetMail.Agent;

internal interface ISignatureSource
{
    Task<RenderedSignature> GetAsync(SignatureKind kind, CancellationToken cancellationToken);
}

/// <summary>
/// Kliče SignetMail API kot trenutno prijavljeni uporabnik: z žetonom Entra ID (WAM, račun iz Windows) ali s
/// Kerberos/Negotiate (<c>UseDefaultCredentials</c>, računalnik v domeni). Brez gesel v agentu.
/// </summary>
internal sealed class SignatureApiClient : ISignatureSource, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly AgentAuthMode _mode;
    private readonly IAccessTokenProvider? _tokens;
    private string? _token;
    private bool _tokenTried;

    public SignatureApiClient(Uri baseAddress, TimeSpan timeout, AgentAuthMode mode = AgentAuthMode.Kerberos, IAccessTokenProvider? tokens = null)
    {
        _mode = mode;
        _tokens = mode == AgentAuthMode.Kerberos ? null : tokens;
        var handler = new HttpClientHandler { UseDefaultCredentials = mode != AgentAuthMode.Entra };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = baseAddress,
            Timeout = timeout,
        };

        var version = typeof(SignatureApiClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"SignetMail.Agent/{version}");
    }

    public async Task<RenderedSignature> GetAsync(SignatureKind kind, CancellationToken cancellationToken)
    {
        var path = $"api/v1/signature?kind={(kind == SignatureKind.Reply ? "reply" : "new")}&images=embed";

        if (!_tokenTried && _tokens is not null)
        {
            _tokenTried = true;
            _token = await _tokens.GetTokenAsync(cancellationToken);
            if (_token is null && _mode == AgentAuthMode.Entra)
            {
                throw new AgentException("Prijava z Entra ID ni uspela (naprava ni pridružena Entra ID ali manjka redirect URI za WAM). Glej agent.log.");
            }
        }

        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (_token is not null)
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _token);
            }

            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new AgentException($"API ni dosegljiv ({_http.BaseAddress}): {ex.Message}", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new AgentException(
                    $"API je vrnil {(int)response.StatusCode} {response.ReasonPhrase} za {path}: {Truncate(body, 300)}");
            }

            return await response.Content.ReadFromJsonAsync<RenderedSignature>(JsonOptions, cancellationToken)
                   ?? throw new AgentException($"API je vrnil prazen odgovor za {path}.");
        }
    }

    public void Dispose() => _http.Dispose();

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}
