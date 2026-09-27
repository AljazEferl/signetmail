using System.Net.Http.Json;
using System.Text.Json;
using SignetMail.Core.Models;

namespace SignetMail.Agent;

internal interface ISignatureSource
{
    Task<RenderedSignature> GetAsync(SignatureKind kind, CancellationToken cancellationToken);
}

/// <summary>
/// Kliče SignetMail API kot trenutno prijavljeni uporabnik.
/// <c>UseDefaultCredentials</c> pomeni Kerberos/Negotiate z Windows prijavo — brez gesel in žetonov v agentu.
/// </summary>
internal sealed class SignatureApiClient : ISignatureSource, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    public SignatureApiClient(Uri baseAddress, TimeSpan timeout)
    {
        var handler = new HttpClientHandler { UseDefaultCredentials = true };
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
        var path = $"api/v1/signature?kind={(kind == SignatureKind.Reply ? "reply" : "new")}";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(path, cancellationToken);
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
