using SignetMail.Api.Signatures;
using SignetMail.Core.Models;

namespace SignetMail.Api.Tests;

public sealed class ImageEmbedderTests : IDisposable
{
    private readonly string _uploads = Path.Combine(Path.GetTempPath(), "signetmail-embed", Guid.NewGuid().ToString("N"));
    private const string Name = "0123456789abcdef0123456789abcdef.png";

    public ImageEmbedderTests()
    {
        Directory.CreateDirectory(_uploads);
        File.WriteAllBytes(Path.Combine(_uploads, Name), [0x89, 0x50, 0x4E, 0x47]);
    }

    [Fact]
    public void Own_uploads_are_embedded_foreign_images_stay_linked()
    {
        var html = $"<img src=\"https://app.example.com/uploads/{Name}\"><img src='https://app.example.com/uploads/{Name}'><img src=\"https://cdn.other.com/b.png\">";
        var signature = new RenderedSignature("t", SignatureKind.New, html, "", "h");

        var result = ImageEmbedder.Embed(signature, _uploads, "https://app.example.com");

        Assert.Equal(html, result.Html);
        Assert.Contains($"src=\"cid:{Name}\"", result.EmbeddedHtml);
        Assert.Contains($"src='cid:{Name}'", result.EmbeddedHtml);
        Assert.Contains("https://cdn.other.com/b.png", result.EmbeddedHtml);
        var image = Assert.Single(result.Images!);
        Assert.Equal("image/png", image.ContentType);
        Assert.Equal(Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47]), image.Base64);
    }

    [Fact]
    public void Without_own_images_nothing_changes()
    {
        var signature = new RenderedSignature("t", SignatureKind.New, "<img src=\"https://app.example.com/uploads/../secret.png\">", "", "h");

        var result = ImageEmbedder.Embed(signature, _uploads, "https://app.example.com/");

        Assert.Null(result.EmbeddedHtml);
        Assert.Null(result.Images);
    }

    public void Dispose() => Directory.Delete(_uploads, recursive: true);
}
