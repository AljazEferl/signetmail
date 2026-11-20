using System.Net;
using Microsoft.AspNetCore.DataProtection;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Identity.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api;
using SignetMail.Api.Addin;
using SignetMail.Api.Auth;
using SignetMail.Api.Data;
using SignetMail.Api.Portal;
using SignetMail.Api.Security;
using SignetMail.Api.Signatures;
using SignetMail.Api.Telemetry;
using SignetMail.Api.Legal;
using SignetMail.Api.Pilots;
using SignetMail.Api.Platform;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Google;
using SignetMail.Api.Mcp;
using SignetMail.Api.Users;
using SignetMail.Core.Assignment;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

var builder = WebApplication.CreateBuilder(args);

// Windows namestitev: storitev "SignetMail" (content root = mapa programa, ne System32) in nastavitve,
// ki jih zapiše namestitveni program (%ProgramData%\SignetMail\config.json). Drugje (Docker, razvoj) se ne zgodi nič.
if (OperatingSystem.IsWindows())
{
    builder.Host.UseWindowsService(o => o.ServiceName = "SignetMail");
    var machineConfig = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SignetMail", "config.json");
    builder.Configuration.AddJsonFile(machineConfig, optional: true, reloadOnChange: false);

    // TLS certifikat vzamemo iz strojne shrambe, kamor ga uvozi namestitveni program. Nalaganje .pfx
    // neposredno iz datoteke tu ne pride v poštev: s privzetimi zastavicami gre zasebni ključ v uporabniško
    // shrambo, do katere navidezni račun "NT SERVICE\\SignetMail" nima dostopa, z EphemeralKeySet pa ključ
    // ostane samo v pomnilniku in Schannel z njim ne zna opraviti strežniškega rokovanja — povezava se
    // sprejme in takoj zapre. V oblaku TLS prevzame Caddy, zato se tam nič od tega ne zgodi.
    var tlsThumbprint = builder.Configuration["SignetMail:Tls:CertificateThumbprint"];
    if (!string.IsNullOrWhiteSpace(tlsThumbprint))
    {
        var tlsPort = int.TryParse(builder.Configuration["SignetMail:Tls:Port"], out var port) ? port : 443;
        var certificate = WindowsCertificates.FromMachineStore(tlsThumbprint);
        builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(tlsPort, listen => listen.UseHttps(certificate)));
    }
}

// ---------- Nastavitve ----------
builder.Services.AddOptions<SignetMailOptions>()
    .Bind(builder.Configuration.GetSection(SignetMailOptions.SectionName))
    .Validate(o => string.IsNullOrWhiteSpace(o.Google.ClientId) || o.Google.AllowedDomains.Count > 0,
        "SignetMail:Google:AllowedDomains mora vsebovati vsaj eno domeno, ko je nastavljen Google:ClientId.")
    .Validate(o => o.Directory.Source is "Sample" or "Graph" or "Google", "SignetMail:Directory:Source mora biti 'Sample', 'Graph' ali 'Google'.")
    .ValidateOnStart();

var signetmail = builder.Configuration.GetSection(SignetMailOptions.SectionName).Get<SignetMailOptions>() ?? new SignetMailOptions();
if (!builder.Environment.IsDevelopment() && !signetmail.AcceptEula)
{
    Console.Error.WriteLine("SignetMail: licenčni pogoji (EULA) niso sprejeti. Preberite jih (https://app.signetmail.si/docs/licensing.html) in nastavite ACCEPT_EULA=true (SignetMail__AcceptEula=true). / Licence terms (EULA) not accepted: set ACCEPT_EULA=true to accept them.");
    Environment.Exit(78);
}

var devAuthEnabled = builder.Environment.IsDevelopment() && signetmail.EnableDevelopmentAuth;
var entraConfigured = !string.IsNullOrWhiteSpace(builder.Configuration["AzureAd:ClientId"]);
var googleSignInConfigured = !string.IsNullOrWhiteSpace(signetmail.Google.ClientId);

builder.AddSecurity(signetmail);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---------- Imenik uporabnikov ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new TenantContext { MultiTenant = signetmail.MultiTenant });
builder.Services.AddSingleton<TenantStore>();
builder.Services.AddSingleton<UserDirectory>();
builder.Services.AddSingleton<UserResolver>();
if (signetmail.Directory.Source == "Graph")
{
    builder.Services.AddSingleton<GraphClientProvider>();
    builder.Services.AddSingleton<IUserSource, GraphUserSource>();
    builder.Services.AddSingleton<IGroupSource, GraphGroupSource>();
}
else if (signetmail.Directory.Source == "Google")
{
    builder.Services.AddGoogleWorkspace();
    builder.Services.AddSingleton<IUserSource, GoogleUserSource>();
    builder.Services.AddSingleton<IGroupSource, GoogleGroupSource>();
}
else
{
    builder.Services.AddSingleton<IUserSource, SampleUserSource>();
    builder.Services.AddSingleton<IGroupSource, SampleGroupSource>();
}

builder.Services.AddSingleton<GroupMembershipService>();

builder.Services.AddSingleton<ManualSyncThrottle>();
builder.Services.AddSingleton<DirectorySyncService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DirectorySyncService>());
builder.Services.AddSingleton<TenantProvisioner>();
builder.Services.AddSingleton<TenantEraser>();
builder.Services.AddScoped<RuleExpiry>();
builder.Services.AddHostedService<RuleExpiryService>();

// ---------- Baza (portal: organizacije, podpisi, verzije, pravila, dostopi, revizija) ----------
// Nastavitve se preberejo ob ustvarjanju konteksta (ne ob zagonu), da jih lahko povozijo testi in okolje.
builder.Services.AddDbContext<SignetMailDbContext>((services, options) =>
{
    var database = services.GetRequiredService<IOptions<SignetMailOptions>>().Value.Database;
    if (database.Provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
    {
        options.UseNpgsql(database.ConnectionString);
    }
    else
    {
        options.UseSqlite(SqlitePaths.Resolve(database.ConnectionString, services.GetRequiredService<IHostEnvironment>().ContentRootPath));
    }
});
builder.Services.AddScoped<DatabaseInitializer>();

// Ključi za Data Protection (z njimi je podpisano stanje pri uvajanju najemnika) gredo poleg baze.
// Brez tega jih .NET pod storitvenim računom brez profila ne more trajno shraniti in se ob vsakem
// ponovnem zagonu ustvarijo novi, s čimer odpre soglasje, ki je v teku, ne bi bilo več mogoče zaključiti.
var databaseSection = builder.Configuration.GetSection($"{SignetMailOptions.SectionName}:Database");
if ((databaseSection["Provider"] ?? "Sqlite").Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
{
    var keyRing = SqlitePaths.KeyRingDirectory(
        databaseSection["ConnectionString"] ?? "Data Source=data/signetmail.db",
        builder.Environment.ContentRootPath);
    if (keyRing is not null)
    {
        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keyRing))
            .SetApplicationName("SignetMail");
    }
}

// ---------- Predloge in podpisi ----------
builder.Services.AddSingleton<LiquidSignatureRenderer>();
builder.Services.AddSingleton<TemplateCatalog>();
builder.Services.AddSingleton<SignatureConfigCache>();
builder.Services.AddSingleton<CampaignStatsRecorder>();
builder.Services.AddHostedService<CampaignStatsFlusher>();
builder.Services.AddSingleton<SignetMail.Api.Licensing.LicenseService>();
builder.Services.AddSingleton<SignetMail.Api.Licensing.LicenseUsageRecorder>();
builder.Services.AddSingleton<SignetMail.Api.Activity.ClientActivityRecorder>();
builder.Services.AddHostedService<SignetMail.Api.Activity.ClientActivityFlusher>();
builder.Services.AddHostedService<SignetMail.Api.Licensing.LicenseUsageFlusher>();
builder.Services.AddHttpClient();
builder.Services.AddHostedService<SignetMail.Api.Telemetry.TelemetryService>();
builder.Services.AddSingleton<VcardLinks>();
builder.Services.AddSingleton<PersonalFields>();
builder.Services.AddSingleton<SignatureService>();
builder.Services.AddScoped<SignetMail.Api.Mcp.ApiTokenService>();
builder.Services.AddScoped<SignetMail.Api.Mcp.McpServer>();

// ---------- Avtentikacija ----------
// En vhod, trije načini:
//   Authorization: Bearer …   → Entra ID žeton (Outlook add-in, admin portal)
//   X-SignetMail-Dev-User: upn     → samo lokalni razvoj
//   sicer                     → Negotiate/Kerberos (Windows agent v domeni)
const string SelectorScheme = "SignetMail";
var auth = builder.Services.AddAuthentication(SelectorScheme)
    .AddPolicyScheme(SelectorScheme, "Bearer / Negotiate", options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            if (googleSignInConfigured && GoogleSignIn.LooksLikeGoogleToken(authorization))
            {
                return GoogleSignIn.SchemeName;
            }

            if (entraConfigured && authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return JwtBearerDefaults.AuthenticationScheme;
            }

            if (devAuthEnabled && context.Request.Headers.ContainsKey(DevHeaderAuthenticationHandler.HeaderName))
            {
                return DevHeaderAuthenticationHandler.SchemeName;
            }

            return NegotiateDefaults.AuthenticationScheme;
        };
    })
    .AddNegotiate();

if (entraConfigured)
{
    auth.AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"), JwtBearerDefaults.AuthenticationScheme);
}

if (googleSignInConfigured)
{
    auth.AddGoogleSignIn(signetmail.Google);
}

if (devAuthEnabled)
{
    auth.AddScheme<AuthenticationSchemeOptions, DevHeaderAuthenticationHandler>(DevHeaderAuthenticationHandler.SchemeName, null);
}

builder.Services.AddAuthorization();

// ---------- Omejitev hitrosti (zaščita vpisa in žetonov pred zlorabo) ----------
static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy("register", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromHours(1) }));
    limiter.AddPolicy("consent", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromHours(1) }));
    limiter.AddPolicy("telemetry", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromHours(1) }));
    // Prijava na pilot: oddaja je redka, strani za uvajanje pa se med postavljanjem osveži večkrat.
    limiter.AddPolicy("pilot", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromHours(1) }));
    limiter.AddPolicy("pilot-onboarding", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromHours(1) }));
    limiter.AddPolicy("mcp", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context), _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
});

// ---------- CORS (Outlook add-in in admin portal tečeta v brskalniku na drugem izvoru) ----------
const string CorsPolicy = "SignetMailClients";
builder.Services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
    .WithOrigins([.. signetmail.CorsOrigins])
    .WithMethods("GET")
    .WithHeaders("Authorization", DevHeaderAuthenticationHandler.HeaderName)
    .SetPreflightMaxAge(TimeSpan.FromHours(1))));
// Obrazec za prijavo na pilot stoji na predstavitveni strani in pošilja JSON, zato brskalnik najprej
// pošlje predpreverjanje. To prestreže vmesna plast CORS, zato mora politika viseti na sami poti.
builder.Services.AddCors(options => options.AddPolicy(PilotEndpoints.FormCorsPolicy, policy => policy
    .WithOrigins([.. signetmail.Pilots.AllowedOrigins])
    .WithMethods("POST")
    .WithHeaders("Content-Type")
    .SetPreflightMaxAge(TimeSpan.FromHours(24))));

var app = builder.Build();

// Shema baze, začetno polnjenje iz konfiguracije (samo prazna baza) in lastniki portala.
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
}

await app.Services.GetRequiredService<TenantStore>().ReloadAsync();

app.UseSecurity(signetmail);

// Zasilno stikalo (SignetMail:Platform:Lockdown=true): ob incidentu strežnik odgovarja samo na /health.
if (signetmail.Platform.Lockdown)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await next();
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsync("SignetMail is temporarily unavailable.");
    });
}

// Dokumentacija: /docs/ vrne index.html (zgradi jo docs/build.mjs ob gradnji slike).
// (UseDefaultFiles z RequestPath bi iskal index.html v korenu wwwroot, zato preusmerimo ročno.)
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
    {
        // Koren strežnika nima vsebine: brez tega Safari na telefonu prazen odgovor ponudi kot datoteko za prenos.
        if (context.Request.Path.Equals("/") || context.Request.Path.Equals("/portal"))
        {
            context.Response.Redirect("/portal/");
            return;
        }

        if (context.Request.Path.Equals("/docs"))
        {
            context.Response.Redirect("/docs/");
            return;
        }

        if (context.Request.Path.Equals("/docs/"))
        {
            context.Request.Path = "/docs/index.html";
        }
    }

    await next();
});

// Diagnostika dodatka: kdo nalaga datoteke dodatka (pot in odjemalec, brez poizvedbe in osebnih podatkov).
// Pomaga ugotoviti, ali Outlook (npr. na telefonu) dodatek res nalaga s tega strežnika.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/addin") && !path.StartsWithSegments("/addin/diag")
        && !path.StartsWithSegments("/addin/assets"))
    {
        var agent = context.Request.Headers.UserAgent.ToString();
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SignetMail.AddinDiag")
            .LogInformation("AddinDiag request={Path} ua={Agent}", path.Value, agent.Length > 200 ? agent[..200] : agent);
    }

    await next();
});

// wwwroot/: logotipi in slike za podpise (npr. /assets/logo.png). Prejemniki jih naložijo neposredno,
// zato morajo biti na javno dosegljivem naslovu.
app.UseStaticFiles(new StaticFileOptions
{
    // Dodatek za Outlook: brez tega Outlook (posebej na telefonu) staro različico hrani ure dolgo.
    // no-cache = vsakič preveri ETag, zato je ponovni prenos le, ko se datoteka res spremeni.
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/addin"))
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache";
        }
    },
});

// CORS pred avtentikacijo: preflight (OPTIONS) nima žetona in mora uspeti brez prijave.
app.UseCors(CorsPolicy);
// (Omejevalnik hitrosti že teče v UseSecurity; tu samo, če je tamkajšnja splošna omejitev izklopljena.)
if (signetmail.Security.RateLimitPerMinute <= 0)
{
    app.UseRateLimiter();
}

app.UseAuthentication();
// Večnajemniški način: najemnik po zahtevku "tid" iz žetona (v enonajemniškem načinu ne naredi nič).
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

// ---------- Endpointi ----------

// Za Checkmk / load balancer. 503, dokler ni bila vsaj ena sinhronizacija uspešna.
app.MapGet("/health", (UserDirectory directory, TenantContext tenants) =>
{
    // Stanje strežnika kaže imenik privzetega najemnika (pri SaaS: najemnik ponudnika); napaka stranke ne ruši zdravja storitve.
    var state = directory.For(tenants.DefaultId);
    // Javno in brez prijave: samo stanje in čas sinhronizacije. Število uporabnikov in besedilo napake
    // (lahko vsebuje podrobnosti Graph/tenanta) ostaneta v dnevniku.
    var body = new
    {
        status = state.LastSyncUtc is null ? "starting" : state.LastError is null ? "ok" : "degraded",
        lastSyncUtc = state.LastSyncUtc,
    };
    return state.LastSyncUtc is null
        ? Results.Json(body, statusCode: StatusCodes.Status503ServiceUnavailable)
        : Results.Ok(body);
}).AllowAnonymous();

var api = app.MapGroup("/api/v1").RequireAuthorization();

PersonalFields.Map(api);

// Podpis za prijavljenega uporabnika: GET /api/v1/signature?kind=new|reply
api.MapGet("/signature", async (string? kind, string? images, HttpContext http, UserResolver resolver, SignatureService signatures, SignetMail.Api.Activity.ClientActivityRecorder activity, IOptions<SignetMailOptions> options, IHostEnvironment environment) =>
{
    SignatureKind? parsed = kind?.Trim().ToLowerInvariant() switch
    {
        null or "" or "new" => SignatureKind.New,
        "reply" => SignatureKind.Reply,
        _ => null,
    };
    if (parsed is null)
    {
        return Results.Problem("Parameter kind mora biti 'new' ali 'reply'.", statusCode: StatusCodes.Status400BadRequest);
    }

    var user = resolver.Resolve(http.User);
    if (user is null)
    {
        return Results.Problem("Prijavljenega uporabnika ni v imeniku.", statusCode: StatusCodes.Status404NotFound);
    }

    try
    {
        // Edini klic, ki šteje vstavitve: add-in in agent pokličeta ta endpoint, ko podpis res vstavljata.
        var publicBaseUrl = AddinEndpoints.PublicBaseUrl(http, options.Value);
        var rendered = await signatures.RenderAsync(
            user, parsed.Value, publicBaseUrl: publicBaseUrl, countInsertion: true,
            cancellationToken: http.RequestAborted);

        // Pregled uvedbe: kdaj je oseba nazadnje dobila podpis po kanalu (add-in, agent).
        var (channel, clientVersion) = SignetMail.Api.Activity.ClientActivityRecorder.Identify(http.Request);
        activity.Record(user, channel, clientVersion);

        // images=embed: dodatna različica z vdelanimi logotipi (add-in in agent); html ostane povezana različica kot rezerva.
        if (options.Value.EmbedImages && string.Equals(images, "embed", StringComparison.OrdinalIgnoreCase))
        {
            rendered = ImageEmbedder.Embed(rendered, LogoUploads.Directory(options, environment), publicBaseUrl);
        }

        return Results.Ok(rendered);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
    }
});

// ---------- Portal ----------
app.MapPortalApi();
app.MapCampaignRedirect();
app.MapMcp();
app.MapOnboarding();
app.MapPlatform();
app.MapTelemetryIngest();
app.MapLegal();
app.MapPilots();

// Nastavitve prijave za spletni portal (SPA je enak za vsa okolja; kaj uporabi, pove ta datoteka).
app.MapGet("/portal/config.json", (IOptions<SignetMailOptions> options) =>
{
    var portal = options.Value.Portal;
    var entra = !string.IsNullOrWhiteSpace(portal.ClientId);
    var google = !string.IsNullOrWhiteSpace(options.Value.Google.ClientId);
    return Results.Ok(new
    {
        authMode = entra ? "entra" : google ? "google" : devAuthEnabled ? "dev" : "none",
        googleClientId = google ? options.Value.Google.ClientId : null,
        clientId = portal.ClientId,
        authority = entra ? $"https://login.microsoftonline.com/{(string.IsNullOrWhiteSpace(portal.TenantId) ? "organizations" : portal.TenantId)}" : null,
        apiScope = portal.ApiScope,
        devUserHeader = devAuthEnabled ? DevHeaderAuthenticationHandler.HeaderName : null,
    });
}).AllowAnonymous();

app.MapAddin(devAuthEnabled);
app.MapUploads();
app.MapGeneratorUploads();
VcardLinks.Map(app);

// SPA: vse poti pod /portal/, ki niso datoteke, vrnejo index.html (usmerjanje v brskalniku).
app.MapFallbackToFile("portal/{*path:nonfile}", "portal/index.html");

// Pomoč pri razvoju: kdo sem po mnenju API-ja in kateri profil je bil najden.
if (app.Environment.IsDevelopment())
{
    api.MapGet("/me", (HttpContext http, UserResolver resolver) => Results.Ok(new
    {
        identity = http.User.Identity?.Name,
        authenticationType = http.User.Identity?.AuthenticationType,
        claims = http.User.Claims.Select(c => new { c.Type, c.Value }),
        profile = resolver.Resolve(http.User),
    }));

    // Predogled podpisa v brskalniku brez prijave:
    //   /dev/preview?upn=ana.novak@primer.si&kind=new|reply&template=compact&org=primer-trgovina
    // template in org sta neobvezna in povozita pravila (za preizkus predlog).
    app.MapGet("/dev/preview", async (string upn, string? kind, string? template, string? org,
        UserDirectory directory, SignatureService signatures) =>
    {
        var user = directory.FindByUpn(upn);
        if (user is null)
        {
            return Results.NotFound($"Uporabnika {upn} ni v imeniku.");
        }

        RenderedSignature rendered;
        try
        {
            rendered = await signatures.RenderAsync(user, kind == "reply" ? SignatureKind.Reply : SignatureKind.New, template, org);
        }
        catch (KeyNotFoundException ex)
        {
            return Results.NotFound(ex.Message);
        }

        var page = $"<!doctype html><meta charset=\"utf-8\"><title>Predogled: {WebUtility.HtmlEncode(upn)}</title>"
                   + $"<body style=\"margin:32px;background:#fff\"><p style=\"font:12px sans-serif;color:#888\">"
                   + $"<a href=\"/dev\">← vsi predogledi</a> · Predloga: {WebUtility.HtmlEncode(rendered.TemplateId)} · hash: {rendered.Hash}</p><hr>"
                   + $"<p style=\"font:14px Arial\">Lep pozdrav,</p>{rendered.Html}<hr>"
                   + $"<pre style=\"font:12px monospace\">{WebUtility.HtmlEncode(rendered.Text)}</pre></body>";
        return Results.Content(page, "text/html; charset=utf-8");
    }).AllowAnonymous();

    // Kazalo: vsak uporabnik × vsak objavljen podpis, za hiter pregled.
    app.MapGet("/dev", async (UserDirectory directory, SignatureConfigCache cache, TimeProvider time) =>
    {
        var snapshot = await cache.GetAsync();
        var html = new StringBuilder("<!doctype html><meta charset=\"utf-8\"><title>SignetMail predogledi</title>")
            .Append("<body style=\"font:14px system-ui,sans-serif;margin:32px\"><h1 style=\"font-size:20px\">SignetMail predogledi</h1>")
            .Append("<p><a href=\"/portal/\">Odpri portal</a></p>")
            .Append("<table cellpadding=\"6\" style=\"border-collapse:collapse\"><tr><th align=\"left\">Uporabnik</th>")
            .Append("<th align=\"left\">Po pravilih</th><th align=\"left\">Vsi objavljeni podpisi</th></tr>");

        foreach (var user in directory.All)
        {
            var upn = Uri.EscapeDataString(user.UserPrincipalName);
            var selected = SignatureService.Select(snapshot, user, time.GetUtcNow());
            html.Append("<tr style=\"border-top:1px solid #ddd\"><td>").Append(WebUtility.HtmlEncode(user.DisplayName))
                .Append("<br><small>").Append(WebUtility.HtmlEncode(user.UserPrincipalName)).Append("</small></td><td>")
                .Append(selected is null
                    ? "<i>brez podpisa</i>"
                    : $"<a href=\"/dev/preview?upn={upn}\">{WebUtility.HtmlEncode(selected.TemplateId)}</a> · {WebUtility.HtmlEncode(selected.OrganizationId ?? "")}"
                      + $" (<a href=\"/dev/preview?upn={upn}&kind=reply\">odgovor</a>)")
                .Append("</td><td>");

            foreach (var id in snapshot.LiveTemplates.Keys.Order(StringComparer.OrdinalIgnoreCase))
            {
                var tid = Uri.EscapeDataString(id);
                html.Append($"<a href=\"/dev/preview?upn={upn}&template={tid}\">{WebUtility.HtmlEncode(id)}</a> ");
            }

            html.Append("</td></tr>");
        }

        return Results.Content(html.Append("</table></body>").ToString(), "text/html; charset=utf-8");
    }).AllowAnonymous();
}

app.Run();

// Za integracijske teste (WebApplicationFactory<Program>).
public partial class Program;
