using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.Identity.Web;
using SignetMail.Api;
using SignetMail.Api.Auth;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

var builder = WebApplication.CreateBuilder(args);

// ---------- Nastavitve ----------
builder.Services.AddOptions<SignetMailOptions>()
    .Bind(builder.Configuration.GetSection(SignetMailOptions.SectionName))
    .Validate(o => o.Directory.Source is "Sample" or "Graph", "SignetMail:Directory:Source mora biti 'Sample' ali 'Graph'.")
    .ValidateOnStart();

var signetmail = builder.Configuration.GetSection(SignetMailOptions.SectionName).Get<SignetMailOptions>() ?? new SignetMailOptions();
var devAuthEnabled = builder.Environment.IsDevelopment() && signetmail.EnableDevelopmentAuth;
var entraConfigured = !string.IsNullOrWhiteSpace(builder.Configuration["AzureAd:ClientId"]);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---------- Imenik uporabnikov ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<UserDirectory>();
builder.Services.AddSingleton<UserResolver>();
if (signetmail.Directory.Source == "Graph")
{
    builder.Services.AddSingleton<IUserSource, GraphUserSource>();
}
else
{
    builder.Services.AddSingleton<IUserSource, SampleUserSource>();
}

builder.Services.AddHostedService<DirectorySyncService>();

// ---------- Predloge in podpisi ----------
builder.Services.AddSingleton<LiquidSignatureRenderer>();
builder.Services.AddSingleton<TemplateCatalog>();
builder.Services.AddSingleton<SignatureService>();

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

if (devAuthEnabled)
{
    auth.AddScheme<AuthenticationSchemeOptions, DevHeaderAuthenticationHandler>(DevHeaderAuthenticationHandler.SchemeName, null);
}

builder.Services.AddAuthorization();

// ---------- CORS (Outlook add-in in admin portal tečeta v brskalniku na drugem izvoru) ----------
const string CorsPolicy = "SignetMailClients";
builder.Services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
    .WithOrigins([.. signetmail.CorsOrigins])
    .WithMethods("GET")
    .WithHeaders("Authorization", DevHeaderAuthenticationHandler.HeaderName)
    .SetPreflightMaxAge(TimeSpan.FromHours(1))));

var app = builder.Build();

// Predloge prevedi takoj ob zagonu, da se napaka v predlogi pokaže pred prvim klicem.
_ = app.Services.GetRequiredService<TemplateCatalog>();

// CORS pred avtentikacijo: preflight (OPTIONS) nima žetona in mora uspeti brez prijave.
app.UseCors(CorsPolicy);
app.UseAuthentication();
app.UseAuthorization();

// ---------- Endpointi ----------

// Za Checkmk / load balancer. 503, dokler ni bila vsaj ena sinhronizacija uspešna.
app.MapGet("/health", (UserDirectory directory) =>
{
    var body = new
    {
        status = directory.LastSyncUtc is null ? "starting" : directory.LastError is null ? "ok" : "degraded",
        users = directory.Count,
        lastSyncUtc = directory.LastSyncUtc,
        lastError = directory.LastError,
    };
    return directory.LastSyncUtc is null
        ? Results.Json(body, statusCode: StatusCodes.Status503ServiceUnavailable)
        : Results.Ok(body);
}).AllowAnonymous();

var api = app.MapGroup("/api/v1").RequireAuthorization();

// Podpis za prijavljenega uporabnika: GET /api/v1/signature?kind=new|reply
api.MapGet("/signature", async (string? kind, HttpContext http, UserResolver resolver, SignatureService signatures) =>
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

    return Results.Ok(await signatures.RenderAsync(user, parsed.Value));
});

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

    // Predogled podpisa v brskalniku brez prijave: /dev/preview?upn=ana.novak@primer.si&kind=new
    app.MapGet("/dev/preview", async (string upn, string? kind, UserDirectory directory, SignatureService signatures) =>
    {
        var user = directory.FindByUpn(upn);
        if (user is null)
        {
            return Results.NotFound($"Uporabnika {upn} ni v imeniku.");
        }

        var rendered = await signatures.RenderAsync(user, kind == "reply" ? SignatureKind.Reply : SignatureKind.New);
        var page = $"<!doctype html><meta charset=\"utf-8\"><title>Predogled: {System.Net.WebUtility.HtmlEncode(upn)}</title>"
                   + $"<body style=\"margin:32px;background:#fff\"><p style=\"font:12px sans-serif;color:#888\">"
                   + $"Predloga: {rendered.TemplateId} · hash: {rendered.Hash}</p><hr>"
                   + $"<p style=\"font:14px Arial\">Lep pozdrav,</p>{rendered.Html}<hr>"
                   + $"<pre style=\"font:12px monospace\">{System.Net.WebUtility.HtmlEncode(rendered.Text)}</pre></body>";
        return Results.Content(page, "text/html; charset=utf-8");
    }).AllowAnonymous();
}

app.Run();

// Za integracijske teste (WebApplicationFactory<Program>).
public partial class Program;
