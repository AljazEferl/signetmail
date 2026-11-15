using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace SignetMail.Api.Security;

/// <summary>Branje strežniškega certifikata iz strojne shrambe pri namestitvi na Windows.</summary>
public static class WindowsCertificates
{
    /// <summary>
    /// Poišče certifikat po prstnem odtisu v LocalMachine\My. Tam ga pusti namestitveni program,
    /// ki storitvenemu računu dodeli tudi pravico branja zasebnega ključa.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static X509Certificate2 FromMachineStore(string thumbprint)
    {
        var wanted = Normalize(thumbprint);
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);

        var match = store.Certificates.FirstOrDefault(c => Normalize(c.Thumbprint) == wanted)
            ?? throw new InvalidOperationException(
                $"TLS certifikata s prstnim odtisom {wanted} ni v shrambi LocalMachine\\My. " +
                "Znova poženite Configure-SignetMail.ps1, da ga uvozi.");

        if (!match.HasPrivateKey)
        {
            throw new InvalidOperationException(
                $"TLS certifikat {wanted} je v shrambi brez zasebnega ključa, zato z njim ni mogoče " +
                "vzpostaviti povezave HTTPS. Uvozite .pfx, ki ključ vsebuje.");
        }

        return match;
    }

    /// <summary>Prstni odtis primerjamo brez presledkov, vezajev in velikih začetnic, ker ga Windows prikazuje na več načinov.</summary>
    private static string Normalize(string? thumbprint) =>
        new string((thumbprint ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
