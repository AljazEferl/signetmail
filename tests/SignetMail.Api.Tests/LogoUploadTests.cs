using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SignetMail.Api.Tests;

/// <summary>Nalaganje logotipov organizacij: pravice, preverjanje vsebine in javni naslov /uploads/.</summary>
public sealed class LogoUploadTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";

    // 1×1 px PNG
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private sealed record Org(Guid Id, Guid? ParentId);
    private sealed record Uploaded(string Url);
    private sealed record AuditEntry(string Action, string Summary);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<Guid> RootId(HttpClient owner) =>
        JsonSerializer.Deserialize<List<Org>>(await owner.GetStringAsync("/api/portal/organizations"), Json)!.Single(o => o.ParentId is null).Id;

    private static Task<HttpResponseMessage> Upload(HttpClient client, Guid organizationId, byte[] body, string contentType = "image/png")
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return client.PostAsync($"/api/portal/organizations/{organizationId}/logo", content);
    }

    [Fact]
    public async Task Admin_uploads_a_png_and_anyone_can_load_it()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var response = await Upload(owner, await RootId(owner), Png);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);

        var url = new Uri(JsonSerializer.Deserialize<Uploaded>(body, Json)!.Url);
        Assert.StartsWith("/uploads/", url.AbsolutePath);
        Assert.EndsWith(".png", url.AbsolutePath);

        // Brez prijave, kot prejemnik pošte.
        var anonymous = factory.CreateClient();
        var image = await anonymous.GetAsync(url.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await image.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", image.Headers.CacheControl?.ToString());
        Assert.Contains("nosniff", image.Headers.GetValues("X-Content-Type-Options"));
    }

    [Fact]
    public async Task Same_image_gets_the_same_address()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = await RootId(owner);

        var first = JsonSerializer.Deserialize<Uploaded>(await (await Upload(owner, root, Png)).Content.ReadAsStringAsync(), Json)!;
        var second = JsonSerializer.Deserialize<Uploaded>(await (await Upload(owner, root, Png)).Content.ReadAsStringAsync(), Json)!;

        Assert.Equal(first.Url, second.Url);
    }

    [Fact]
    public async Task Upload_is_written_to_the_audit_log()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var response = await Upload(owner, await RootId(owner), Png);
        Assert.True(response.IsSuccessStatusCode);

        var audit = JsonSerializer.Deserialize<List<AuditEntry>>(await owner.GetStringAsync("/api/portal/audit?take=50"), Json)!;
        Assert.Contains(audit, e => e.Action == "organization.logo");
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/json")]
    [InlineData("multipart/form-data; boundary=x")]
    public async Task Only_image_content_types_are_accepted(string contentType)
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var response = await Upload(owner, await RootId(owner), Png, contentType);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Content_must_really_be_a_png_jpeg_or_gif()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = await RootId(owner);

        var text = await Upload(owner, root, "to ni slika"u8.ToArray());
        var svg = await Upload(owner, root, "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray(), "image/svg+xml");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, text.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, svg.StatusCode);
    }

    [Fact]
    public async Task Too_large_image_is_rejected()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var big = new byte[1_048_576 + 1];
        Png.CopyTo(big, 0);

        var response = await Upload(owner, await RootId(owner), big);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Person_without_a_role_cannot_upload_and_unknown_organization_is_404()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = await RootId(owner);
        var marko = await factory.CreateUserClientAsync(Marko);

        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(marko, root, Png)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Upload(owner, Guid.NewGuid(), Png)).StatusCode);
    }

    [Theory]
    [InlineData("/uploads/nesmisel.png")]
    [InlineData("/uploads/00000000000000000000000000000000.png")]
    [InlineData("/uploads/00000000000000000000000000000000.svg")]
    public async Task Unknown_or_malformed_upload_names_are_404(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
