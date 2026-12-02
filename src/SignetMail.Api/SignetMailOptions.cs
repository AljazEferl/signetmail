using SignetMail.Core.Assignment;

namespace SignetMail.Api;

public sealed class SignetMailOptions
{
    public const string SectionName = "SignetMail";

    /// <summary>
    /// Ni več v uporabi: SignetMail je odprta koda pod AGPL-3.0 in se zažene brez potrjevanja pogojev.
    /// Lastnost ostaja, da obstoječe namestitve z ACCEPT_EULA=true v .env še naprej delujejo brez spremembe.
    /// </summary>
    [Obsolete("Ni več v uporabi: zagon ne zahteva potrditve pogojev.")]
    public bool AcceptEula { get; set; }

    public DirectoryOptions Directory { get; set; } = new();
    public DatabaseOptions Database { get; set; } = new();
    public PortalOptions Portal { get; set; } = new();
    public GraphOptions Graph { get; set; } = new();
    public SecurityOptions Security { get; set; } = new();
    public LicenseOptions License { get; set; } = new();

    /// <summary>Upravljanje storitve (SaaS): konzola ponudnika za stranke.</summary>
    public PlatformOptions Platform { get; set; } = new();
    public PilotsOptions Pilots { get; set; } = new();

    public TelemetryOptions Telemetry { get; set; } = new();

    /// <summary>Podatki ponudnika storitve za pravne strani (/legal/…).</summary>
    public LegalOptions Legal { get; set; } = new();
    public GoogleOptions Google { get; set; } = new();
    public McpOptions Mcp { get; set; } = new();

    /// <summary>Nalaganje slik za brezplačni generator podpisov na predstavitveni strani (samo strežnik ponudnika).</summary>
    public GeneratorOptions Generator { get; set; } = new();

    /// <summary>
    /// Večnajemniški način (storitev za več strank): vsak najemnik ima ločene podatke, najemnik se določi ob prijavi.
    /// Izklopljeno (privzeto) = ena stranka, kot pri namestitvi na lastnem strežniku.
    /// </summary>
    public bool MultiTenant { get; set; }

    /// <summary>
    /// Slike s tega strežnika (logotipi) add-in in agent vdelata v sporočilo, da jih prejemnik vidi brez klika
    /// "prenesi slike". Izklop = vedno povezane slike.
    /// </summary>
    public bool EmbedImages { get; set; } = true;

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

    /// <summary>
    /// Javni naslov strežnika, npr. https://app.signetmail.si (za manifest add-ina in config.json).
    /// Prazno = iz zahteve (za reverse proxyjem vklopi ASPNETCORE_FORWARDEDHEADERS_ENABLED=true).
    /// </summary>
    public string? PublicUrl { get; set; }
}

public sealed class DirectoryOptions
{
    /// <summary>"Sample" (lokalni JSON, za razvoj), "Graph" (Entra ID) ali "Google" (Google Workspace).</summary>
    public string Source { get; set; } = "Sample";

    public string SampleFile { get; set; } = "sample-users.json";

    /// <summary>Neobvezna lokalna dopolnitev (ni v gitu) — tja dodaj sebe za preizkus agenta in add-ina.</summary>
    public string? LocalSampleFile { get; set; } = "sample-users.local.json";

    /// <summary>Skupine za razvoj (Source = Sample): [{ id, displayName, members: [upn] }]. Prazno = brez skupin.</summary>
    public string? SampleGroupsFile { get; set; } = "sample-groups.json";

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

public sealed class DatabaseOptions
{
    /// <summary>"Sqlite" (privzeto, ena datoteka) ali "Postgres".</summary>
    public string Provider { get; set; } = "Sqlite";

    /// <summary>Relativna pot SQLite datoteke se razreši glede na content root.</summary>
    public string ConnectionString { get; set; } = "Data Source=data/signetmail.db";
}

public sealed class PortalOptions
{
    /// <summary>
    /// UPN-ji, ki ob zagonu dobijo vlogo Lastnik (Owner) na ravni celotnega sistema, če je še nimajo.
    /// Tako se v prazen sistem sploh lahko prijaviš; ostale dostope nato urejaš v portalu.
    /// </summary>
    public List<string> Owners { get; set; } = [];

    /// <summary>Slug korenske organizacije, ustvarjene iz <see cref="SignetMailOptions.Organization"/> ob prvem zagonu.</summary>
    public string RootOrganizationSlug { get; set; } = "default";

    /// <summary>
    /// Mapa za naložene logotipe (relativno glede na content root). V Dockerju naj bo znotraj volumna /app/data.
    /// Datoteke streže javni naslov /uploads/, ker jih prejemniki e-pošte naložijo neposredno.
    /// </summary>
    public string UploadsPath { get; set; } = "data/uploads";

    /// <summary>Client ID registracije portala (SPA) v Entra ID. Prazno = Entra prijava izklopljena.</summary>
    public string? ClientId { get; set; }

    /// <summary>Tenant ID ali "organizations" za več tenantov.</summary>
    public string? TenantId { get; set; }

    /// <summary>Scope API-ja, npr. api://&lt;client-id-API-ja&gt;/access_as_user.</summary>
    public string? ApiScope { get; set; }
}

public sealed class GeneratorOptions
{
    /// <summary>false (privzeto) = pot /api/public/generator/image ne obstaja. Vklopi se samo na strežniku ponudnika.</summary>
    public bool Enabled { get; set; }

    /// <summary>Strani, ki smejo nalagati (CORS).</summary>
    public string[] AllowedOrigins { get; set; } = ["https://signetmail.si", "https://www.signetmail.si"];

    /// <summary>Mapa za slike; privzeto data/generator (ni v kopijah baze).</summary>
    public string? UploadsPath { get; set; }

    /// <summary>Največja skupna velikost mape v MB; ko je polna, nalaganje vrne 507.</summary>
    public int MaxTotalMegabytes { get; set; } = 2048;
}

public sealed class SecurityOptions
{
    /// <summary>Največ zahtevkov na minuto z enega naslova (0 = brez omejitve).</summary>
    public int RateLimitPerMinute { get; set; } = 600;

    /// <summary>Strožja omejitev za javne poti brez prijave (/c/… klik na pasico, /uploads/…).</summary>
    public int AnonymousRateLimitPerMinute { get; set; } = 120;
}

public sealed class TelemetryOptions
{
    /// <summary>false = funkcija je povsem izklopljena (portal ne vpraša in ne pošilja nič). Privzeto lastnik izbere sam (opt-in).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// true = spremembe v portalu so zaklenjene, dokler lastnik ne sprejme licenčnih pogojev (EULA). Velja samo, ko je <see cref="Enabled"/> true.
    /// Objavljeni podpisi delujejo vedno.
    /// </summary>
    public bool RequireAcceptance { get; set; } = true;

    /// <summary>Naslov, na katerega se pošilja anonimna statistika (samo ob privolitvi lastnika).</summary>
    public string Endpoint { get; set; } = "https://app.signetmail.si/api/telemetry/ping";

    /// <summary>Samo strežnik ponudnika: sprejema statistiko drugih namestitev.</summary>
    public bool AcceptPings { get; set; }
}

public sealed class LicenseOptions
{
    /// <summary>Licenčni ključ (neobvezno). Ključ, vnesen v portalu, ima prednost in se shrani v bazo.</summary>
    public string? Key { get; set; }

    /// <summary>Javni ključ za preverjanje licenc (base64, SubjectPublicKeyInfo). Prazno = vgrajeni ključ izdajatelja.</summary>
    public string? PublicKey { get; set; }

    /// <summary>Brez ključa velja brezplačni načrt Community (vse funkcije, brez omejitve uporabnikov, brez poteka in zaklepa). false = stari 30-dnevni preizkus.</summary>
    public bool Community { get; set; } = true;
}

public sealed class GoogleOptions
{
    /// <summary>Pot do JSON ključa servisnega računa (z domain-wide delegation).</summary>
    public string? ServiceAccountKeyFile { get; set; }

    /// <summary>Vsebina JSON ključa (alternativa datoteki; npr. iz skrivnosti okolja).</summary>
    public string? ServiceAccountKeyJson { get; set; }

    /// <summary>Super admin, v imenu katerega servisni račun bere imenik (Admin SDK zahteva admina).</summary>
    public string? AdminEmail { get; set; }

    /// <summary>OAuth Client ID (Web) za prijavo v portal z Google računom. Prazno = Google prijava izklopljena.</summary>
    public string? ClientId { get; set; }

    /// <summary>Domene (Google "hd"), katerih računi se smejo prijaviti v portal, npr. ["podjetje.si"]. Obvezno ob nastavljenem ClientId.</summary>
    public List<string> AllowedDomains { get; set; } = [];

    /// <summary>Samodejno potiskanje podpisov v Gmail (sendAs) za vse uporabnike z dodeljenim podpisom.</summary>
    public bool PushSignatures { get; set; }

    public int PushIntervalMinutes { get; set; } = 60;
}

/// <summary>Povezave za orodja z umetno inteligenco (MCP, Model Context Protocol): bralni dostop do podatkov portala z dostopnim žetonom.</summary>
public sealed class McpOptions
{
    /// <summary>Izklop odstrani endpoint /mcp in ustvarjanje žetonov.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Dodatni izvori (Origin), ki smejo klicati /mcp iz brskalnika. Zahteve brez glave Origin (Claude, namizni odjemalci,
    /// strežniške povezave) in zahteve z izvorom strežnika samega so vedno dovoljene.
    /// </summary>
    public List<string> AllowedOrigins { get; set; } = [];
}

/// <summary>Nastavitve ponudnika storitve (večnajemniški način).</summary>
public sealed class PlatformOptions
{
    /// <summary>
    /// UPN-ji skrbnikov storitve. Konzola za vse stranke je dostopna samo tem osebam, in to samo, če so prijavljeni
    /// v imenik ponudnika (privzeti najemnik), nikoli iz imenika stranke.
    /// </summary>
    public List<string> Admins { get; set; } = [];

    /// <summary>
    /// Nove stranke so takoj aktivne. Privzeto false: stranka po vpisu čaka na potrditev ponudnika
    /// (preprečuje, da bi nekdo vpisal tuje podjetje in postal njegov Lastnik).
    /// </summary>
    public bool AutoApprove { get; set; }

    /// <summary>Zasilno stikalo: ko je true, strežnik odgovarja samo na /health (vse ostalo 503). Nastavi in ponovno zaženi.</summary>
    public bool Lockdown { get; set; }
}

/// <summary>Prijava podjetij na pilot (samo strežnik ponudnika; drugod poti /api/public/pilot-request ni).</summary>
public sealed class PilotsOptions
{
    /// <summary>false (privzeto) = obrazec in stran za uvajanje ne obstajata.</summary>
    public bool Enabled { get; set; }

    /// <summary>Domena, pod katero nastajajo poddomene pilotov, npr. signetmail.si → acme.signetmail.si.</summary>
    public string BaseDomain { get; set; } = "";

    /// <summary>Koliko dni traja pilot; izpiše se stranki, da rok pozna vnaprej.</summary>
    public int Days { get; set; } = 30;

    /// <summary>Koliko prijav, ki čakajo na odločitev, sprejmemo, preden obrazec zapremo.</summary>
    public int MaxPending { get; set; } = 20;

    /// <summary>Mapa z javnimi deli certifikatov pilotov (&lt;ime&gt;.cer); tja jih odloži new-pilot.sh.</summary>
    public string CertificateDirectory { get; set; } = "data/pilots";

    /// <summary>
    /// Strani, s katerih sme obrazec oddati prijavo (CORS). Obrazec stoji na predstavitveni strani,
    /// API pa na poddomeni, zato gre za zahtevo čez izvora in brskalnik brez teh glav POST zavrne.
    /// </summary>
    public string[] AllowedOrigins { get; set; } = ["https://signetmail.si", "https://www.signetmail.si"];
}

/// <summary>Kdo je ponudnik storitve (stranka pogodbe). Brez teh podatkov se nova stranka ne more vpisati.</summary>
public sealed class LegalOptions
{
    /// <summary>Polno ime ponudnika, npr. "Ime Priimek s.p." ali "Podjetje d.o.o.".</summary>
    public string? OperatorName { get; set; }

    /// <summary>Naslov sedeža (ulica, pošta, država).</summary>
    public string? Address { get; set; }

    /// <summary>Matična številka.</summary>
    public string? RegistrationNumber { get; set; }

    /// <summary>Davčna številka oziroma ID za DDV, če ga ima ponudnik.</summary>
    public string? VatId { get; set; }

    /// <summary>E-pošta za podporo in pravna obvestila.</summary>
    public string? ContactEmail { get; set; }

    /// <summary>E-pošta za vprašanja o zasebnosti; privzeto <see cref="ContactEmail"/>.</summary>
    public string? PrivacyEmail { get; set; }

    /// <summary>Datum veljavnosti besedil (ISO), spremeni se ob vsaki spremembi pogojev.</summary>
    public string TermsVersion { get; set; } = "2026-10-07";

    public string PrivacyContact => string.IsNullOrWhiteSpace(PrivacyEmail) ? ContactEmail ?? "" : PrivacyEmail;

    /// <summary>Vsi podatki, ki jih zahtevajo pogodba in obvestila o zasebnosti, so izpolnjeni.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(OperatorName) && !string.IsNullOrWhiteSpace(Address)
        && !string.IsNullOrWhiteSpace(ContactEmail)
        && (!string.IsNullOrWhiteSpace(RegistrationNumber) || !string.IsNullOrWhiteSpace(VatId));
}
