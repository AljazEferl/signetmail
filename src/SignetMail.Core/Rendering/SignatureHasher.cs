using System.Security.Cryptography;
using System.Text;

namespace SignetMail.Core.Rendering;

public static class SignatureHasher
{
    /// <summary>Kratek (16 hex znakov) SHA-256 odtis HTML in tekstovne verzije.</summary>
    public static string Compute(string html, string text)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(text);

        var bytes = Encoding.UTF8.GetBytes(html + "\0" + text);
        return Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
    }
}
