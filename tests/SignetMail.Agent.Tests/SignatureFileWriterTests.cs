using System.Text;
using SignetMail.Agent.Outlook;
using SignetMail.Core.Models;

namespace SignetMail.Agent.Tests;

public sealed class SignatureFileWriterTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "signetmail-tests", Guid.NewGuid().ToString("N"));

    private static readonly RenderedSignature Signature =
        new("default", SignatureKind.New, "<b>Špela</b>", "Špela\nFinance", "abc");

    [Fact]
    public void Embedded_images_go_to_the_files_folder_next_to_the_htm()
    {
        var writer = new SignatureFileWriter(_directory);
        var name = "0123456789abcdef0123456789abcdef.png";
        var signature = Signature with
        {
            Html = "<img src=\"https://x/uploads/" + name + "\">",
            EmbeddedHtml = "<img src=\"cid:" + name + "\">",
            Images = [new SignatureImage(name, "image/png", Convert.ToBase64String([1, 2, 3]))],
        };

        var paths = writer.Write("SignetMail Reply", signature);

        Assert.Contains("src=\"SignetMail%20Reply_files/" + name + "\"", File.ReadAllText(paths[0]));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(_directory, "SignetMail Reply_files", name)));
    }

    [Fact]
    public void Writes_htm_txt_and_rtf_with_correct_encodings()
    {
        var writer = new SignatureFileWriter(_directory);

        var paths = writer.Write("SignetMail", Signature);

        Assert.Equal(["SignetMail.htm", "SignetMail.txt", "SignetMail.rtf"], paths.Select(Path.GetFileName));

        var htmBytes = File.ReadAllBytes(paths[0]);
        Assert.False(htmBytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()), "HTM naj bo UTF-8 brez BOM");
        Assert.Contains("<b>Špela</b>", Encoding.UTF8.GetString(htmBytes));

        var txtBytes = File.ReadAllBytes(paths[1]);
        Assert.True(txtBytes.AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), "TXT naj bo UTF-16 LE z BOM");
        Assert.Equal("Špela\nFinance", File.ReadAllText(paths[1]));

        Assert.Contains(@"\u352?pela", File.ReadAllText(paths[2]));
    }

    [Fact]
    public void Exists_is_true_only_when_all_three_files_exist()
    {
        var writer = new SignatureFileWriter(_directory);
        Assert.False(writer.Exists("SignetMail"));

        writer.Write("SignetMail", Signature);
        Assert.True(writer.Exists("SignetMail"));

        File.Delete(writer.PathsFor("SignetMail")[2]);
        Assert.False(writer.Exists("SignetMail"));
    }

    [Fact]
    public void Overwrites_existing_files_and_leaves_no_temp_files()
    {
        var writer = new SignatureFileWriter(_directory);
        writer.Write("SignetMail", Signature);
        writer.Write("SignetMail", Signature with { Html = "<i>novo</i>" });

        Assert.Contains("<i>novo</i>", File.ReadAllText(writer.PathsFor("SignetMail")[0]));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
