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
        WriteAtomic(paths[0], SignatureFormats.ToHtmlDocument(signature.Html), Utf8NoBom);
        // Outlook tekstovne podpise bere zanesljivo kot UTF-16 z BOM.
        WriteAtomic(paths[1], signature.Text, Encoding.Unicode);
        WriteAtomic(paths[2], SignatureFormats.ToRtf(signature.Text), Encoding.ASCII);

        return paths;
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
