using System.Text;
using SignetMail.Core.Models;

namespace SignetMail.Agent.Outlook;

/// <summary>
/// Zapiše en podpis v mapo Signatures kot trojček datotek, ki jih klasični Outlook pričakuje:
/// <c>Ime.htm</c> (HTML maili), <c>Ime.txt</c> (navaden tekst) in <c>Ime.rtf</c> (RTF maili).
/// Vsaka datoteka se najprej zapiše začasno in nato atomarno zamenja, da Outlook
/// nikoli ne prebere pol zapisane datoteke.
/// </summary>
internal sealed class SignatureFileWriter(string signaturesDirectory)
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string SignaturesDirectory { get; } = signaturesDirectory;

    public bool Exists(string signatureName) => PathsFor(signatureName).All(File.Exists);

    public IReadOnlyList<string> Write(string signatureName, RenderedSignature signature)
    {
        Directory.CreateDirectory(SignaturesDirectory);

        var paths = PathsFor(signatureName);
        WriteAtomic(paths[0], SignatureFormats.ToHtmlDocument(HtmlWithLocalImages(signatureName, signature)), Utf8NoBom);
        // Outlook tekstovne podpise bere zanesljivo kot UTF-16 z BOM.
        WriteAtomic(paths[1], signature.Text, Encoding.Unicode);
        WriteAtomic(paths[2], SignatureFormats.ToRtf(signature.Text), Encoding.ASCII);

        return paths;
    }

    /// <summary>
    /// Vdelane slike (logotip) zapiše v mapo <c>Ime_files</c> poleg .htm, kot to naredi Outlook sam; Outlook jih ob
    /// pošiljanju vdela v sporočilo, zato jih prejemnik vidi brez "prenesi slike". Brez slik ostane povezana različica.
    /// </summary>
    private string HtmlWithLocalImages(string signatureName, RenderedSignature signature)
    {
        if (string.IsNullOrEmpty(signature.EmbeddedHtml) || signature.Images is not { Count: > 0 } images)
        {
            return signature.Html;
        }

        var folderName = SignatureFormats.SafeFileName(signatureName) + "_files";
        var folder = Path.Combine(SignaturesDirectory, folderName);
        Directory.CreateDirectory(folder);
        var html = signature.EmbeddedHtml;
        foreach (var image in images)
        {
            // Ime slike določi strežnik (vsebinski hash); vseeno ne dovolimo poti zunaj mape.
            var name = Path.GetFileName(image.ContentId);
            if (name.Length == 0 || name != image.ContentId)
            {
                return signature.Html;
            }

            File.WriteAllBytes(Path.Combine(folder, name), Convert.FromBase64String(image.Base64));
            html = html.Replace($"cid:{name}", $"{Uri.EscapeDataString(folderName)}/{name}", StringComparison.Ordinal);
        }

        return html;
    }

    /// <summary>Poti v vrstnem redu: .htm, .txt, .rtf.</summary>
    public string[] PathsFor(string signatureName)
    {
        var baseName = Path.Combine(SignaturesDirectory, SignatureFormats.SafeFileName(signatureName));
        return [baseName + ".htm", baseName + ".txt", baseName + ".rtf"];
    }

    private static void WriteAtomic(string path, string content, Encoding encoding)
    {
        var temp = path + ".signetmail.tmp";
        File.WriteAllText(temp, content, encoding);
        File.Move(temp, path, overwrite: true);
    }
}
