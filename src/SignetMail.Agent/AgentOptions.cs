using System.Text.Json;

namespace SignetMail.Agent;

/// <summary>
/// Nastavitve agenta. Berejo se iz <c>signetmail-agent.json</c> poleg .exe,
/// ukazna vrstica pa jih lahko povozi.
/// </summary>
internal sealed record AgentOptions
{
    public const string DefaultConfigFileName = "signetmail-agent.json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Naslov SignetMail API-ja, npr. https://signetmail.example.local/</summary>
    public string ApiBaseUrl { get; init; } = "";

    /// <summary>Ime podpisa za nove maile, kot ga uporabnik vidi v Outlooku.</summary>
    public string SignatureName { get; init; } = "SignetMail";

    /// <summary>Ime kratkega podpisa za odgovore in posredovanja.</summary>
    public string ReplySignatureName { get; init; } = "SignetMail Reply";

    /// <summary>Nastavi podpisa kot privzeta v klasičnem Outlooku.</summary>
    public bool SetAsDefault { get; init; } = true;

    /// <summary>Izklopi roaming podpise, sicer jih Outlook prepiše z oblaka.</summary>
    public bool DisableRoamingSignatures { get; init; } = true;

    /// <summary>Različica Office v registru (16.0 velja za 2016, 2019, 2021, 2024 in Microsoft 365).</summary>
    public string OfficeVersion { get; init; } = "16.0";

    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>Zapiši datoteke tudi, če se hash ni spremenil.</summary>
    public bool Force { get; init; }

    /// <summary>Samo preveri in zapiši v dnevnik, ne spreminjaj datotek ali registra.</summary>
    public bool DryRun { get; init; }

    /// <summary>Prijava v API: auto (Entra ID, sicer Kerberos), entra ali kerberos.</summary>
    public AgentAuthMode Auth { get; init; } = AgentAuthMode.Auto;

    /// <summary>Če tiha prijava z Entra ID ne uspe, odpri prijavno okno (samo ročni zagon z --sign-in).</summary>
    public bool SignIn { get; init; }

    public static AgentOptions Load(string path)
    {
        if (!File.Exists(path))
        {
            return new AgentOptions();
        }

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<AgentOptions>(stream, JsonOptions) ?? new AgentOptions();
    }

    /// <summary>
    /// Podprti argumenti: <c>--config pot</c>, <c>--api-url url</c>, <c>--auth auto|entra|kerberos</c>, <c>--sign-in</c>, <c>--force</c>, <c>--dry-run</c>.
    /// </summary>
    public static AgentOptions FromArgs(string[] args, string defaultConfigPath)
    {
        var configPath = ValueAfter(args, "--config") ?? defaultConfigPath;
        var options = Load(configPath);

        if (ValueAfter(args, "--api-url") is { } apiUrl)
        {
            options = options with { ApiBaseUrl = apiUrl };
        }

        if (ValueAfter(args, "--auth") is { } auth)
        {
            options = options with
            {
                Auth = Enum.TryParse<AgentAuthMode>(auth, ignoreCase: true, out var mode)
                    ? mode
                    : throw new AgentException($"--auth mora biti auto, entra ali kerberos (ne {auth})."),
            };
        }

        return options with
        {
            SignIn = options.SignIn || args.Contains("--sign-in", StringComparer.OrdinalIgnoreCase),
            Force = options.Force || args.Contains("--force", StringComparer.OrdinalIgnoreCase),
            DryRun = options.DryRun || args.Contains("--dry-run", StringComparer.OrdinalIgnoreCase),
        };
    }

    public Uri GetApiBaseUri()
    {
        if (string.IsNullOrWhiteSpace(ApiBaseUrl))
        {
            throw new AgentException($"apiBaseUrl ni nastavljen (v {DefaultConfigFileName} ali z --api-url).");
        }

        // Končna poševnica je nujna, sicer HttpClient pri relativnih poteh odreže zadnji segment.
        var url = ApiBaseUrl.Trim();
        if (!url.EndsWith('/'))
        {
            url += "/";
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            throw new AgentException($"apiBaseUrl ni veljaven URL: {ApiBaseUrl}");
        }

        return uri;
    }

    private static string? ValueAfter(string[] args, string name)
    {
        var index = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}

internal sealed class AgentException(string message, Exception? inner = null) : Exception(message, inner);
