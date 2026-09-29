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

    /// <summary>Javni naslov brez končne poševnice: nastavitev PublicUrl ali shema in gostitelj zahteve.</summary>
    public static string PublicBaseUrl(HttpContext http, SignetMailOptions options) =>
        !string.IsNullOrWhiteSpace(options.PublicUrl)
            ? options.PublicUrl.TrimEnd('/')
            : $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}".TrimEnd('/');
}
