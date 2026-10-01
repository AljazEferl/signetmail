namespace SignetMail.Core.Campaigns;

/// <summary>
/// Loči klike ljudi od samodejnih odpiranj (varnostni pregledovalniki povezav, predogledi, roboti).
/// Preverja se samo v pomnilniku — glava User-Agent se nikoli ne shrani.
/// </summary>
public static class ClickFilter
{
    private static readonly string[] AutomatedMarkers =
    [
        "bot", "crawler", "spider", "preview", "scanner", "monitor", "fetch", "curl/", "wget/", "python-requests",
        "go-http-client", "java/", "okhttp", "libwww", "headlesschrome", "safelinks", "barracuda", "proofpoint",
        "mimecast", "symantec", "trend micro", "ironport", "forcepoint", "zscaler", "slackbot", "skypeurlpreview",
        "bingpreview", "googleimageproxy", "yahoo! slurp",
    ];

    /// <summary>Ali je zahteva najverjetneje samodejna. Prazen User-Agent ali metoda, ki ni GET, štejeta kot samodejna.</summary>
    public static bool IsAutomated(string? method, string? userAgent)
    {
        if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return true;
        }

        return AutomatedMarkers.Any(marker => userAgent.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
