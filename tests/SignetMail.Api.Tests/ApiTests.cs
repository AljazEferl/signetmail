using System.Net;
using System.Text.Json;

namespace SignetMail.Api.Tests;

public sealed class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string DevHeader = "X-SignetMail-Dev-User";

    [Fact]
    public async Task Health_reports_synced_sample_users()
    {
        var client = await factory.CreateReadyClientAsync();

        using var response = await client.GetAsync("/health");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal("ok", body.RootElement.GetProperty("status").GetString());
        // Javno stanje ne sme razkrivati števila uporabnikov ali besedila napak.
        Assert.False(body.RootElement.TryGetProperty("users", out _));
        Assert.False(body.RootElement.TryGetProperty("lastError", out _));
    }

    [Fact]
    public async Task Signature_for_dev_user_uses_default_template()
    {
        var client = await factory.CreateReadyClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=new");
        request.Headers.Add(DevHeader, "ana.novak@primer.si");

        using var response = await client.SendAsync(request);
        var signature = await response.ReadSignatureAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("default", signature!.TemplateId);
        Assert.Contains("Ana Novak", signature.Html);
        Assert.Contains("https://localhost:7180/assets/logo-primer.png", signature.Html);
        Assert.Equal(16, signature.Hash.Length);
    }

    [Fact]
    public async Task Reply_kind_and_invalid_kind()
    {
        var client = await factory.CreateReadyClientAsync();

        using var reply = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=reply");
        reply.Headers.Add(DevHeader, "ana.novak@primer.si");
        using var replyResponse = await client.SendAsync(reply);
        Assert.Equal("Reply", (await replyResponse.ReadSignatureAsync())!.Kind);

        using var invalid = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=nesmisel");
        invalid.Headers.Add(DevHeader, "ana.novak@primer.si");
        using var invalidResponse = await client.SendAsync(invalid);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_gets_404()
    {
        var client = await factory.CreateReadyClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature");
        request.Headers.Add(DevHeader, "nihce@nikjer.si");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Signature_without_identity_is_rejected()
    {
        var client = await factory.CreateReadyClientAsync();

        using var response = await client.GetAsync("/api/v1/signature");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Cors_preflight_from_addin_origin_is_allowed_without_auth()
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/signature?kind=new");
        request.Headers.Add("Origin", "https://localhost:3000");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", DevHeader.ToLowerInvariant());

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("https://localhost:3000", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Cors_preflight_from_unknown_origin_gets_no_allow_header()
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/signature");
        request.Headers.Add("Origin", "https://zlobna-stran.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");

        using var response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Logo_is_served_as_static_file()
    {
        var client = factory.CreateClient();

        using var response = await client.GetAsync("/assets/logo-primer-trgovina.png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Preview_can_force_template_and_organization()
    {
        var client = await factory.CreateReadyClientAsync();

        var html = await client.GetStringAsync("/dev/preview?upn=marko.kranjc@primer.si&template=compact&org=primer-trgovina");

        Assert.Contains("Predloga: compact", html);
        Assert.Contains("Primer Trgovina d.o.o.", html);
        Assert.Contains("logo-primer-trgovina.png", html);
    }

    [Fact]
    public async Task Preview_with_unknown_template_is_404()
    {
        var client = await factory.CreateReadyClientAsync();

        using var response = await client.GetAsync("/dev/preview?upn=marko.kranjc@primer.si&template=ne-obstaja");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Dev_index_lists_users_and_templates()
    {
        var client = await factory.CreateReadyClientAsync();

        var html = await client.GetStringAsync("/dev");

        Assert.Contains("Ana Novak", html);
        Assert.Contains("template=compact", html);
        Assert.Contains("template=default", html);
    }
}
