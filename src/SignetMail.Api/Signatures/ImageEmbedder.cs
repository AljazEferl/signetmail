using System.Net;
using System.Text.RegularExpressions;
using SignetMail.Core.Models;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Pripravi različico podpisa z vdelanimi slikami: <c>&lt;img src="https://strežnik/uploads/x.png"&gt;</c> postane
/// <c>cid:x.png</c>, slika pa se priloži kot base64. Vdela samo slike z lastnega strežnika (naložene v portal),
/// nikoli tujih naslovov (strežnik ne prenaša poljubnih URL-jev). Pasice kampanj ostanejo povezane, ker štejejo klike.
/// </summary>
public static partial class ImageEmbedder
{
    /// <summary>Največja skupna velikost vdelanih slik (prevelike slike ostanejo povezane).</summary>
    public const long MaxTotalBytes = 1_500_000;

    [GeneratedRegex("""(<img\b[^>]*?\bsrc\s*=\s*)(["'])([^"']+)\2""", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ImageSource();

    [GeneratedRegex("^[0-9a-f]{32}\\.(png|jpg|gif)$")]
    private static partial Regex UploadName();

    public static RenderedSignature Embed(RenderedSignature signature, string uploadsDirectory, string publicBaseUrl)
    {
        var prefix = publicBaseUrl.TrimEnd('/') + Portal.LogoUploads.RoutePrefix;
        var images = new Dictionary<string, SignatureImage>(StringComparer.Ordinal);
        long total = 0;

        var html = ImageSource().Replace(signature.Html, match =>
        {
            var source = WebUtility.HtmlDecode(match.Groups[3].Value);
            if (!source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return match.Value;
            var name = source[prefix.Length..];
            if (!UploadName().IsMatch(name)) return match.Value;

            if (!images.ContainsKey(name))
            {
                var path = Path.Combine(uploadsDirectory, name);
                if (!File.Exists(path)) return match.Value;
                var bytes = File.ReadAllBytes(path);
                if (total + bytes.Length > MaxTotalBytes) return match.Value;
                total += bytes.Length;
                images[name] = new SignatureImage(name, Portal.LogoUploads.ContentTypeFor(name), Convert.ToBase64String(bytes));
            }

            return $"{match.Groups[1].Value}{match.Groups[2].Value}cid:{name}{match.Groups[2].Value}";
        });

        return images.Count == 0 ? signature : signature with { EmbeddedHtml = html, Images = [.. images.Values] };
    }
}
