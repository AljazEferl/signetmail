using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SignetMail.Api.Tests;

/// <summary>Nalaganje slik za brezplačni generator podpisov: privzeto izklopljeno, samo PNG/JPEG, CORS samo za predstavitveno stran.</summary>
public sealed class GeneratorUploadTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("signetmail-generator-").FullName;

    // 1×1 px PNG
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private WebApplicationFactory<Program> Factory(bool enabled) =>
        new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SignetMail:Generator:Enabled", enabled ? "true" : "false");
            builder.UseSetting("SignetMail:Generator:UploadsPath", _dir);
        });

    private static HttpRequestMessage Post(byte[] body, string contentType = "image/png")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/generator/image") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        request.Headers.Add("Origin", "https://signetmail.si");
        return request;
    }

    [Fact]
    public async Task Disabled_by_default()
    {
        using var factory = Factory(enabled: false);
        var response = await factory.CreateClient().SendAsync(Post(Png));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Uploads_a_png_and_serves_it_publicly_with_cors_for_the_site()
    {
        using var factory = Factory(enabled: true);
        var client = factory.CreateClient();

        var response = await client.SendAsync(Post(Png));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        Assert.Equal("https://signetmail.si", response.Headers.GetValues("Access-Control-Allow-Origin").Single());

        var url = new Uri(JsonDocument.Parse(body).RootElement.GetProperty("url").GetString()!);
        Assert.StartsWith("/g/", url.AbsolutePath);
        var image = await client.GetAsync(url.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Rejects_other_formats_and_foreign_origins_get_no_cors()
    {
        using var factory = Factory(enabled: true);
        var client = factory.CreateClient();

        var gif = await client.SendAsync(Post("GIF89a\x01\x00\x01\x00"u8.ToArray(), "image/gif"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, gif.StatusCode);

        var svg = await client.SendAsync(Post("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray(), "image/svg+xml"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, svg.StatusCode);

        var request = Post(Png);
        request.Headers.Remove("Origin");
        request.Headers.Add("Origin", "https://evil.example");
        var foreign = await client.SendAsync(request);
        Assert.False(foreign.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Rejects_images_that_are_too_large()
    {
        using var factory = Factory(enabled: true);
        var big = new byte[GeneratorUploadsMax + 10];
        Png.CopyTo(big, 0);
        var response = await factory.CreateClient().SendAsync(Post(big));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    private const int GeneratorUploadsMax = 400 * 1024;

    [Fact]
    public void Reads_png_and_jpeg_dimensions()
    {
        Assert.Equal((1, 1), Portal.GeneratorUploads.Dimensions(Png, "png"));
        // Minimalna glava JPEG: SOI, SOF0 z višino 20 in širino 30.
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x14, 0x00, 0x1E, 0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01];
        Assert.Equal((30, 20), Portal.GeneratorUploads.Dimensions(jpeg, "jpg"));
    }
}
