using System.Security;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Addin;

/// <summary>
/// Outlook add-in, gostovan na API-ju pod /addin/ (datoteke iz wwwroot/addin, glej build.mjs --hosted).
/// Manifest in config.json se sestavita iz nastavitev strežnika, zato ista slika deluje na vsakem naslovu.
/// </summary>
public static class AddinEndpoints
{
    public const string ManifestTemplatePath = "addin/manifest.template.xml";
    public const string ClassicScriptTemplatePath = "addin/commands-classic.template.js";

    public static void MapAddin(this WebApplication app, bool devAuthEnabled)
    {
        // Nastavitve, ki jih add-in prebere ob zagonu: kje je API in kako se prijavi (ista aplikacija kot portal).
        app.MapGet("/addin/config.json", (HttpContext http, IOptions<SignetMailOptions> options) =>
        {
            var signetmail = options.Value;
            var portal = signetmail.Portal;
            object? auth = null;
            if (!string.IsNullOrWhiteSpace(portal.ClientId))
            {
                var tenant = string.IsNullOrWhiteSpace(portal.TenantId) ? "organizations" : portal.TenantId;
                auth = new
                {
                    clientId = portal.ClientId,
                    authority = $"https://login.microsoftonline.com/{tenant}",
                    scope = string.IsNullOrWhiteSpace(portal.ApiScope) ? $"api://{portal.ClientId}/access_as_user" : portal.ApiScope,
                };
            }

            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { apiBaseUrl = PublicBaseUrl(http, signetmail) + "/", devAuth = devAuthEnabled, auth });
        }).AllowAnonymous();

        MapClassicAndDiag(app);

        // Manifest za namestitev v Microsoft 365 admin centru (Integrated apps → Upload custom apps).
        app.MapGet("/addin/manifest.xml", (HttpContext http, IWebHostEnvironment env, IOptions<SignetMailOptions> options) =>
        {
            var template = env.WebRootFileProvider.GetFileInfo(ManifestTemplatePath);
            if (!template.Exists)
            {
                return Results.Problem(
                    "Add-in ni zgrajen za gostovanje (npm run build:hosted v src/signetmail-addin).",
                    statusCode: StatusCodes.Status404NotFound);
            }

            using var reader = new StreamReader(template.CreateReadStream());
            var addinUrl = SecurityElement.Escape(PublicBaseUrl(http, options.Value) + "/addin");
            var manifest = reader.ReadToEnd().Replace("{{ADDIN_URL}}", addinUrl, StringComparison.Ordinal);
            return Results.Text(manifest, "application/xml; charset=utf-8");
        }).AllowAnonymous();
    }

    private static void MapClassicAndDiag(WebApplication app)
    {
        // JavaScript za JS-only runtime (klasični Outlook, telefon): tam ni relativnih naslovov, zato API vanj vstavi svoj javni naslov.
        app.MapGet("/addin/commands-classic.js", (HttpContext http, IWebHostEnvironment env, IOptions<SignetMailOptions> options) =>
        {
            var template = env.WebRootFileProvider.GetFileInfo(ClassicScriptTemplatePath);
            if (!template.Exists)
            {
                return Results.NotFound();
            }

            using var reader = new StreamReader(template.CreateReadStream());
            var baseUrl = new string(PublicBaseUrl(http, options.Value).Where(c => c is not ('"' or '\\' or '\'' or '<' or '>') && !char.IsControl(c)).ToArray());
            http.Response.Headers.CacheControl = "no-cache";
            return Results.Text(reader.ReadToEnd().Replace("__SIGNETMAIL_PUBLIC_URL__", baseUrl, StringComparison.Ordinal), "text/javascript; charset=utf-8");
        }).AllowAnonymous();

        // Diagnostika samodejnega zagona (predvsem telefon, kjer ni konzole): zapis v dnevnik, brez osebnih podatkov.
        app.MapGet("/addin/diag", (string? e, string? p, string? v, string? h, ILoggerFactory loggers) =>
        {
            static string Clean(string? value) =>
                new string((value ?? "").Take(300).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            loggers.CreateLogger("SignetMail.AddinDiag").LogInformation(
                "AddinDiag event={Event} platform={Platform} version={Version} host={Host}", Clean(e), Clean(p), Clean(v), Clean(h));
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting("telemetry");
    }

    /// <summary>Javni naslov brez končne poševnice: nastavitev PublicUrl ali shema in gostitelj zahteve.</summary>
    public static string PublicBaseUrl(HttpContext http, SignetMailOptions options) =>
        !string.IsNullOrWhiteSpace(options.PublicUrl)
            ? options.PublicUrl.TrimEnd('/')
            : $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}".TrimEnd('/');
}
