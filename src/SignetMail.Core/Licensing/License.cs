using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignetMail.Core.Licensing;

public enum LicenseKind
{
    /// <summary>Preizkusna licenca (izdana ročno, npr. podaljšan trial).</summary>
    Trial,

    /// <summary>Plačana licenca.</summary>
    Paid,

    /// <summary>Notranja uporaba (lastnik produkta): brez poteka in brez omejitve uporabnikov.</summary>
    Internal,

    /// <summary>Vgrajeni brezplačni načrt (Community): vse funkcije do omejitve uporabnikov, brez poteka in brez zaklepa.</summary>
    Community,
}

/// <summary>Vsebina licence. Podpisana je, zato je ni mogoče spremeniti, ne da bi se podpis pokvaril.</summary>
public sealed record LicenseClaims
{
    /// <summary>Enolična oznaka licence (za sledenje izdanih ključev).</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Customer { get; init; } = "";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public LicenseKind Kind { get; init; } = LicenseKind.Paid;

    public DateTimeOffset IssuedUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Konec veljavnosti; null = brez poteka.</summary>
    public DateTimeOffset? ExpiresUtc { get; init; }

    /// <summary>Največ aktivnih uporabnikov (prejeli podpis v zadnjih 30 dneh); 0 = neomejeno.</summary>
    public int MaxUsers { get; init; }
}

/// <summary>
/// Podpis in preverjanje licenčnih ključev. Oblika: <c>SM1.&lt;base64url JSON&gt;.&lt;base64url podpis&gt;</c>,
/// podpis ECDSA P-256/SHA-256 (v .NET vgrajen, brez dodatnih knjižnic).
/// Strežnik pozna samo javni ključ; zasebni ključ je samo pri izdajatelju.
/// </summary>
public static class LicenseCodec
{
    private const string Prefix = "SM1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static ECDsa GenerateKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public static string Sign(LicenseClaims claims, ECDsa privateKey)
    {
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims, Json));
        var signature = privateKey.SignData(Encoding.ASCII.GetBytes($"{Prefix}.{payload}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{Prefix}.{payload}.{Base64Url(signature)}";
    }

    /// <summary>Javni ključ v obliki base64 (SubjectPublicKeyInfo), kot se vpiše v nastavitve.</summary>
    public static string ExportPublicKey(ECDsa key) => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());

    public static string ExportPrivateKey(ECDsa key) => Convert.ToBase64String(key.ExportPkcs8PrivateKey());

    public static ECDsa ImportPrivateKey(string base64)
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(base64.Trim()), out _);
        return key;
    }

    /// <summary>Preveri podpis in prebere vsebino. Vrne false pri vsaki napaki (poškodovan ključ, napačen podpis, neveljaven javni ključ).</summary>
    public static bool TryVerify(string? license, string? publicKeyBase64, out LicenseClaims claims)
    {
        claims = new LicenseClaims();
        if (string.IsNullOrWhiteSpace(license) || string.IsNullOrWhiteSpace(publicKeyBase64))
        {
            return false;
        }

        try
        {
            var parts = license.Trim().Split('.');
            if (parts.Length != 3 || parts[0] != Prefix)
            {
                return false;
            }

            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64.Trim()), out _);
            var valid = key.VerifyData(
                Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), FromBase64Url(parts[2]), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (!valid)
            {
                return false;
            }

            var parsed = JsonSerializer.Deserialize<LicenseClaims>(FromBase64Url(parts[1]), Json);
            if (parsed is null)
            {
                return false;
            }

            claims = parsed;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '=');
        return Convert.FromBase64String(s);
    }
}
