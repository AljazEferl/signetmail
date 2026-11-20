using System.Text.Json;

namespace SignetMail.Api.Data;

/// <summary>Zapis pripada najemniku (podjetju-stranki); baza samodejno prikaže samo zapise trenutnega najemnika.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

public enum TenantStatus
{
    Active,

    /// <summary>Ustavljen (neplačan, zahteva stranke): prijava ni mogoča, podpisi se več ne izdajajo.</summary>
    Suspended,

    /// <summary>Nova stranka čaka na potrditev ponudnika (zaščita pred zlorabo vpisa); do potrditve ne more uporabljati storitve.</summary>
    Pending,
}

/// <summary>Najemnik: stranka storitve. Ena namestitev pri stranki ima samo enega (privzetega).</summary>
public sealed class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>Microsoft Entra tenant ID (zahtevek "tid" v žetonu); prazno za privzetega najemnika enonajemniške namestitve.</summary>
    public string? EntraTenantId { get; set; }

    /// <summary>Glavna e-poštna domena (informativno).</summary>
    public string? PrimaryDomain { get; set; }

    public TenantStatus Status { get; set; } = TenantStatus.Active;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Kdaj je skrbnik stranke dovolil dostop do imenika (admin consent); prazno = še ne.</summary>
    public DateTime? ConsentedUtc { get; set; }
}

// Namerno brez navigacijskih lastnosti: odnosi so tuji ključi, celovitost preverja koda portala.
// Časi so vedno UTC DateTime (SQLite ne zna urejati po DateTimeOffset).

/// <summary>
/// Organizacija (podjetje) v drevesu, npr. Skupina Acme → Acme. Polja (<c>org.*</c> v predlogi)
/// se dedujejo od staršev: otrok nastavi samo tisto, kar se razlikuje.
/// </summary>
public sealed class Organization : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Kratko unikatno ime za URL-je in konfiguracijo, npr. "acme".</summary>
    public string Slug { get; set; } = "";

    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }

    /// <summary>Polja organizacije kot JSON objekt (name, address, website, logoUrl, accentColor …).</summary>
    public string FieldsJson { get; set; } = "{}";

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    public Dictionary<string, string> GetFields() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(FieldsJson) ?? [];

    public void SetFields(IReadOnlyDictionary<string, string> fields) =>
        FieldsJson = JsonSerializer.Serialize(fields.Where(f => !string.IsNullOrWhiteSpace(f.Key))
            .ToDictionary(f => f.Key.Trim(), f => f.Value ?? ""));
}

/// <summary>Stanje objave. Zahteva za pregled osnutka je ločena (<see cref="SignatureTemplate.ReviewRequested"/>).</summary>
public enum TemplateStatus
{
    /// <summary>Še nikoli objavljen.</summary>
    Draft,

    /// <summary>Objavljena verzija se uporablja v podpisih.</summary>
    Live,

    /// <summary>Izklopljen: pravila, ki kažejo nanj, se preskočijo.</summary>
    Disabled,
}

/// <summary>
/// Podpis (predloga). Uporabniki vedno dobijo OBJAVLJENO verzijo (<see cref="PublishedVersion"/>);
/// urejanje spreminja samo osnutek, zato se nedokončane spremembe nikoli ne pokažejo.
/// </summary>
public sealed class SignatureTemplate : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }

    /// <summary>Unikatno kratko ime, npr. "default" (tudi <c>TemplateId</c> v odgovoru API-ja).</summary>
    public string Slug { get; set; } = "";

    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public TemplateStatus Status { get; set; } = TemplateStatus.Draft;

    // Osnutek
    public string NewHtml { get; set; } = "";
    public string NewText { get; set; } = "";
    public string? ReplyHtml { get; set; }
    public string? ReplyText { get; set; }

    /// <summary>Številka objavljene verzije, ki jo dobijo uporabniki; null = nikoli objavljen.</summary>
    public int? PublishedVersion { get; set; }

    /// <summary>Osnutek se razlikuje od objavljene verzije.</summary>
    public bool HasUnpublishedChanges { get; set; } = true;

    /// <summary>Urednik je osnutek poslal v pregled; admin ga lahko objavi. Vsaka nova sprememba zahtevo prekliče.</summary>
    public bool ReviewRequested { get; set; }

    public string? ReviewRequestedBy { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string UpdatedBy { get; set; } = "";
}

/// <summary>Nespremenljiv posnetek objavljene vsebine — zgodovina in povrnitev.</summary>
public sealed class TemplateVersion : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TemplateId { get; set; }
    public int Version { get; set; }
    public string NewHtml { get; set; } = "";
    public string NewText { get; set; } = "";
    public string? ReplyHtml { get; set; }
    public string? ReplyText { get; set; }
    public string? Comment { get; set; }
    public DateTime PublishedUtc { get; set; } = DateTime.UtcNow;
    public string PublishedBy { get; set; } = "";
}

/// <summary>
/// Pravilo: uporabniki, ki ustrezajo kriterijem, dobijo podpis <see cref="TemplateId"/>
/// s podatki organizacije <see cref="OrganizationId"/>. Pravila se preverjajo po <see cref="Priority"/>.
/// </summary>
public sealed class AssignmentRule : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid TemplateId { get; set; }
    public int Priority { get; set; }
    public bool Enabled { get; set; } = true;
    public string? Description { get; set; }

    public string? Department { get; set; }
    public string? CompanyName { get; set; }
    public string? UpnSuffix { get; set; }

    /// <summary>JSON seznam UPN-jev imenovanih oseb (glej <c>Audience</c>); prazno = brez omejitve na osebe.</summary>
    public string? PeopleJson { get; set; }

    /// <summary>JSON seznam skupin {id, name}; prazno = brez omejitve na skupine.</summary>
    public string? GroupsJson { get; set; }

    /// <summary>Časovno omejeno pravilo (akcija): velja od (vključno), UTC. Prazno = od vedno.</summary>
    public DateTime? StartsUtc { get; set; }

    /// <summary>Velja do (izključno), UTC. Po izteku se pravilo samodejno izklopi (<see cref="Enabled"/> = false).</summary>
    public DateTime? EndsUtc { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Kampanja s pasico: slika s povezavo se doda na konec podpisa uporabnikov, ki ustrezajo občinstvu, v časovnem oknu.
/// Kliki gredo prek /c/&lt;Id&gt; (štetje in preusmeritev); preusmeritev deluje tudi po koncu kampanje, ker stari maili ostanejo v nabiralnikih.
/// </summary>
public sealed class Campaign : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string BannerUrl { get; set; } = "";
    public string TargetUrl { get; set; } = "";
    public string AltText { get; set; } = "";

    /// <summary>Vrednost za utm_campaign (male črke, številke, - in _).</summary>
    public string UtmCampaign { get; set; } = "";

    public bool IncludeInReplies { get; set; }
    public int Priority { get; set; }
    public bool Enabled { get; set; } = true;

    public string? Department { get; set; }
    public string? CompanyName { get; set; }
    public string? UpnSuffix { get; set; }
    public string? PeopleJson { get; set; }
    public string? GroupsJson { get; set; }

    public DateTime? StartsUtc { get; set; }
    public DateTime? EndsUtc { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = "";

    /// <summary>
    /// Kdo je kampanjo potrdil (Admin). Prazno = čaka na potrditev in se ne vstavlja v podpise.
    /// Kampanjo lahko pripravi Editor (npr. marketing), v živo jo spusti Admin; vsaka vsebinska sprememba Editorja potrditev razveljavi.
    /// </summary>
    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedUtc { get; set; }
}

/// <summary>
/// Dnevni seštevki kampanje. Namenoma NI osebnih podatkov: brez IP naslovov, User-Agenta, piškotkov ali podatkov o prejemniku.
/// </summary>
public sealed class CampaignDayStat : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid CampaignId { get; set; }

    /// <summary>Dan po UTC.</summary>
    public DateOnly Day { get; set; }

    /// <summary>Kolikokrat je bil podpis s pasico vstavljen v novo sporočilo (pošiljateljeva stran, ne prejemnikova).</summary>
    public long Served { get; set; }

    /// <summary>Kliki ljudi na pasico (samodejni pregledovalniki povezav so izločeni).</summary>
    public long Clicks { get; set; }
}

public enum PortalRole
{
    None = 0,

    /// <summary>Ogled podpisov, pravil in predogledov.</summary>
    Viewer = 1,

    /// <summary>Urejanje osnutkov in pošiljanje v pregled.</summary>
    Editor = 2,

    /// <summary>Objava, pravila, dostopi in podatki organizacije (tudi hčerinskih).</summary>
    Admin = 3,

    /// <summary>Vse, vključno z organizacijami na najvišji ravni in globalnimi dostopi.</summary>
    Owner = 4,
}

public enum ScopeType
{
    Global,
    Organization,
    Template,
}

/// <summary>Vloga osebe na ravni celotnega sistema, organizacije (z vsemi pod njo) ali enega podpisa.</summary>
public sealed class RoleAssignment : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>UPN (male črke) ali Entra object id.</summary>
    public string Principal { get; set; } = "";

    public string? DisplayName { get; set; }
    public PortalRole Role { get; set; }
    public ScopeType ScopeType { get; set; }
    public Guid? ScopeId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = "";
}

/// <summary>Revizijska sled: kdo je kdaj kaj spremenil.</summary>
public sealed class AuditEntry : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public Guid? EntityId { get; set; }
    public Guid? OrganizationId { get; set; }
    public string Summary { get; set; } = "";
}

/// <summary>Majhne nastavitve sistema (ključ → vrednost): začetek preizkusa, licenčni ključ, sol za razpršitev.</summary>
public sealed class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>
/// Kdo je prejel podpis in kdaj nazadnje (dan, UTC) — samo za štetje aktivnih uporabnikov pri licenci.
/// Shrani se SHA-256 razpršek (s soljo te namestitve), nikoli UPN ali ime.
/// </summary>
public sealed class LicenseUsageRow : ITenantOwned
{
    public Guid TenantId { get; set; }

    public string UserHash { get; set; } = "";
    public DateOnly LastSeenDay { get; set; }
}

/// <summary>
/// Dostopni žeton za povezave (MCP): omogoča orodjem z umetno inteligenco branje podatkov portala.
/// Shrani se samo SHA-256 razpršek; žeton se pokaže enkrat, ob ustvarjanju. Privzeto je samo za branje (glej <see cref="ApiToken.CanWrite"/>).
/// </summary>
public sealed class ApiToken : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>SHA-256 (šestnajstiško) celotnega žetona.</summary>
    public string TokenHash { get; set; } = "";

    /// <summary>Začetek žetona za prepoznavo v seznamu (npr. "smt_AbCd"); sam po sebi ne omogoča dostopa.</summary>
    public string Prefix { get; set; } = "";

    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresUtc { get; set; }
    public DateTime? LastUsedUtc { get; set; }
    public DateTime? RevokedUtc { get; set; }

    /// <summary>
    /// Žeton sme tudi pripravljati spremembe (osnutki podpisov, kampanje, izklopljena pravila). Objava in potrditev
    /// ostaneta ročni v portalu. Brez tega je žeton samo za branje.
    /// </summary>
    public bool CanWrite { get; set; }
}

/// <summary>
/// Kdaj je oseba nazadnje dobila podpis po posameznem kanalu (add-in, agent): za pregled uvedbe in iskanje ljudi,
/// pri katerih podpis ne deluje. Samo čas in različica odjemalca, nič o sporočilih.
/// </summary>
public sealed class ClientActivity : ITenantOwned
{
    public Guid TenantId { get; set; }
    public string Upn { get; set; } = "";
    public string Channel { get; set; } = "";
    public DateTime LastSeenUtc { get; set; }
    public string? ClientVersion { get; set; }
}

/// <summary>Slika v knjižnici (logotip, pasica, druga slika za podpise). Datoteka je v mapi uploads pod imenom-hashem.</summary>
public sealed class UploadedImage : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Ime datoteke (vsebinski hash + končnica), del javnega naslova /uploads/&lt;ime&gt;.</summary>
    public string FileName { get; set; } = "";
    public string? OriginalName { get; set; }
    public string Kind { get; set; } = "image";
    public long Size { get; set; }
    public DateTime UploadedUtc { get; set; }
    public string UploadedBy { get; set; } = "";
}

/// <summary>Vrednost polja, ki ga uporabnik uredi sam (glej <c>PersonalFields</c>).</summary>
public sealed class PersonalFieldValue : ITenantOwned
{
    public Guid TenantId { get; set; }
    public string Upn { get; set; } = "";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>
/// Prijava podjetja na pilot (samo na strežniku ponudnika). Oddaja obrazca ne ustvari ničesar — zapiše se zahteva,
/// ki jo ponudnik pregleda in potrdi. Žeton je naslov strani za uvajanje, ki jo stranka odpre, preden sploh
/// lahko kam vstopi: do prijave v portal pride šele, ko v svojem najemniku naredi registracijo aplikacije.
/// </summary>
public sealed class PilotRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Kratko ime instance: mapa, ime vsebnika in poddomena.</summary>
    public string Slug { get; set; } = "";
    public string Host { get; set; } = "";

    public string Company { get; set; } = "";
    public string Domain { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string ContactEmail { get; set; } = "";

    /// <summary>Dokazilo o privolitvi: kdaj in katero različico pogojev in DPA je oseba potrdila.</summary>
    public DateTime TermsAcceptedUtc { get; set; }
    public string TermsVersion { get; set; } = "";

    /// <summary>Naključni žeton v naslovu strani za uvajanje; edino, kar varuje to stran, zato ga ne izpisujemo v dnevnik.</summary>
    public string Token { get; set; } = "";

    /// <summary>entra (Microsoft 365) ali google (Google Workspace); odloči, katera navodila dobi stranka.</summary>
    public string Platform { get; set; } = "entra";

    /// <summary>Vpiše ju skrbnik stranke na strani za uvajanje, ko naredi registracijo aplikacije (Microsoft 365).</summary>
    public string? EntraTenantId { get; set; }
    public string? EntraClientId { get; set; }

    /// <summary>Super skrbnik, v imenu katerega servisni račun bere imenik (Google Workspace).</summary>
    public string? GoogleAdminEmail { get; set; }

    /// <summary>OAuth Client ID za prijavo v portal z Google računom.</summary>
    public string? GoogleClientId { get; set; }

    public PilotRequestStatus Status { get; set; } = PilotRequestStatus.New;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedUtc { get; set; }
    public string? Note { get; set; }
}

public enum PilotRequestStatus
{
    /// <summary>Oddana, čaka na ponudnika.</summary>
    New = 0,

    /// <summary>Ponudnik je potrdil; instanco je mogoče zagnati (new-pilot.sh --from-request).</summary>
    Approved = 1,

    /// <summary>Instanca teče.</summary>
    Live = 2,
    Rejected = 3,
}
