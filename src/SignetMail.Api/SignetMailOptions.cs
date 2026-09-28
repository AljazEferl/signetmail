using SignetMail.Core.Assignment;

namespace SignetMail.Api;

public sealed class SignetMailOptions
{
    public const string SectionName = "SignetMail";

    public DirectoryOptions Directory { get; set; } = new();
    public GraphOptions Graph { get; set; } = new();

    /// <summary>Mapa s predlogami, relativno na content root.</summary>
    public string TemplatesPath { get; set; } = "templates";

    public string DefaultTemplate { get; set; } = TemplateAssignment.DefaultTemplateId;

    /// <summary>Pravila se preverjajo po vrsti, prvo ujemanje zmaga.</summary>
    public List<TemplateRule> Rules { get; set; } = [];

    /// <summary>Podatki, skupni vsem (logo, naslov, splet) — v predlogi kot <c>org.*</c>.</summary>
    public Dictionary<string, string> Organization { get; set; } = [];

    /// <summary>
    /// Dodatni profili organizacij (npr. hčerinska podjetja). Pravilo jih izbere z <c>OrganizationId</c>;
    /// vrednosti povozijo ali dopolnijo <see cref="Organization"/>.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Organizations { get; set; } = [];

    /// <summary>
    /// Dovoli prijavo z glavo X-SignetMail-Dev-User. Deluje SAMO v okolju Development,
    /// ne glede na to nastavitev.
    /// </summary>
    public bool EnableDevelopmentAuth { get; set; }

    /// <summary>
    /// Izvori (origin), ki smejo klicati API iz brskalnika — Outlook add-in in admin portal,
    /// npr. "https://addin.signetmail.si". Prazno = CORS izklopljen.
    /// </summary>
    public List<string> CorsOrigins { get; set; } = [];
}

public sealed class DirectoryOptions
{
    /// <summary>"Sample" (lokalni JSON, za razvoj) ali "Graph" (Entra ID).</summary>
    public string Source { get; set; } = "Sample";

    public string SampleFile { get; set; } = "sample-users.json";

    /// <summary>Neobvezna lokalna dopolnitev (ni v gitu) — tja dodaj sebe za preizkus agenta in add-ina.</summary>
    public string? LocalSampleFile { get; set; } = "sample-users.local.json";

    public int SyncIntervalMinutes { get; set; } = 60;
}

public sealed class GraphOptions
{
    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";

    /// <summary>Pot do .pfx certifikata aplikacije (Linux/containerji).</summary>
    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }

    /// <summary>Odtis certifikata v Windows shrambi (CurrentUser\My ali LocalMachine\My).</summary>
    public string? CertificateThumbprint { get; set; }
}
