using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;

namespace SignetMail.Api.Pilots;

public sealed record EntraInput(string TenantId, string ClientId);

/// <param name="AdminEmail">Super skrbnik, v imenu katerega servisni račun bere imenik.</param>
/// <param name="ClientId">OAuth Client ID za prijavo v portal z Google računom.</param>
public sealed record GoogleInput(string AdminEmail, string ClientId);

/// <summary>
/// Stran za uvajanje stranke (/uvod/&lt;žeton&gt;). Skrbnik stranke je tu, preden se lahko kamor koli prijavi:
/// prijava v portal je mogoča šele, ko v svojem najemniku naredi registracijo aplikacije. Zato stran ni za
/// prijavljene, varuje pa jo žeton v naslovu, ki ga pozna samo prejemnik povabila.
/// </summary>
public static class OnboardingEndpoints
{
    private const string Csp = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    private static async Task<PilotRequest?> Find(string token, SignetMailDbContext db, IOptions<SignetMailOptions> options, CancellationToken ct)
    {
        if (!options.Value.Pilots.Enabled || string.IsNullOrWhiteSpace(token) || token.Length is < 16 or > 64)
        {
            return null;
        }

        return await db.PilotRequests.FirstOrDefaultAsync(r => r.Token == token, ct);
    }

    public static async Task<IResult> Page(string token, string? lang, HttpContext http, SignetMailDbContext db,
        IOptions<SignetMailOptions> options, IHostEnvironment environment, CancellationToken ct)
    {
        var request = await Find(token, db, options, ct);
        if (request is null || request.Status == PilotRequestStatus.Rejected)
        {
            return Results.NotFound();
        }

        http.Response.Headers.ContentSecurityPolicy = Csp;
        // Stran se med postavljanjem spreminja (vpisana ID-ja, zagnana instanca), zato je ne hranimo v predpomnilniku.
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        var thumbprint = PilotCertificates.Thumbprint(request.Slug, options.Value, environment.ContentRootPath);
        return Results.Content(OnboardingPage.Render(request, lang == "en" ? "en" : "sl", options.Value, thumbprint),
            "text/html; charset=utf-8");
    }

    /// <summary>Skrbnik stranke vpiše ID najemnika in aplikacije, ki ju dobi po registraciji; instanco zažene ponudnik.</summary>
    public static async Task<IResult> SaveGoogle(string token, GoogleInput input, SignetMailDbContext db,
        IOptions<SignetMailOptions> options, TimeProvider time, CancellationToken ct)
    {
        var request = await Find(token, db, options, ct);
        if (request is null || request.Status == PilotRequestStatus.Rejected || request.Platform != "google")
        {
            return Results.NotFound();
        }

        var adminEmail = (input.AdminEmail ?? "").Trim();
        var clientId = (input.ClientId ?? "").Trim();
        var errors = new Dictionary<string, string[]>();
        if (!adminEmail.Contains('@', StringComparison.Ordinal) || adminEmail.Length > 256)
            errors["adminEmail"] = ["Vpišite e-naslov super skrbnika, npr. admin@podjetje.si."];
        if (!clientId.EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase) || clientId.Length > 128)
            errors["clientId"] = ["OAuth Client ID se konča z .apps.googleusercontent.com."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        request.GoogleAdminEmail = adminEmail;
        request.GoogleClientId = clientId;
        if (request.Status == PilotRequestStatus.New)
        {
            request.Note = $"Stranka je vpisala podatke Google {time.GetUtcNow().UtcDateTime:yyyy-MM-dd HH:mm} UTC.";
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { saved = true });
    }

    public static async Task<IResult> SaveEntra(string token, EntraInput input, SignetMailDbContext db,
        IOptions<SignetMailOptions> options, TimeProvider time, CancellationToken ct)
    {
        var request = await Find(token, db, options, ct);
        if (request is null || request.Status == PilotRequestStatus.Rejected || request.Platform != "entra")
        {
            return Results.NotFound();
        }

        var tenantId = (input.TenantId ?? "").Trim();
        var clientId = (input.ClientId ?? "").Trim();
        var errors = new Dictionary<string, string[]>();
        if (!Guid.TryParse(tenantId, out _)) errors["tenantId"] = ["ID najemnika je GUID, npr. 00000000-0000-0000-0000-000000000000."];
        if (!Guid.TryParse(clientId, out _)) errors["clientId"] = ["ID aplikacije je GUID, npr. 00000000-0000-0000-0000-000000000000."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        request.EntraTenantId = tenantId;
        request.EntraClientId = clientId;
        if (request.Status == PilotRequestStatus.New)
        {
            request.Note = $"Stranka je vpisala ID-ja {time.GetUtcNow().UtcDateTime:yyyy-MM-dd HH:mm} UTC.";
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { saved = true });
    }

    /// <summary>Javni del certifikata, ki ga stranka naloži v svojo registracijo aplikacije. Zasebni ključ ostane na strežniku.</summary>
    public static async Task<IResult> Certificate(string token, SignetMailDbContext db, IOptions<SignetMailOptions> options,
        IHostEnvironment environment, CancellationToken ct)
    {
        var request = await Find(token, db, options, ct);
        if (request is null) return Results.NotFound();

        var path = PilotCertificates.PublicPath(request.Slug, options.Value, environment.ContentRootPath);
        if (path is null || !File.Exists(path)) return Results.NotFound();

        return Results.File(await File.ReadAllBytesAsync(path, ct), "application/x-x509-ca-cert", $"graph-{request.Slug}.cer");
    }

    /// <summary>
    /// »Preveri povezavo«: pove, kje v postopku stranka je. Instanca pilota je svoj strežnik, zato jo vprašamo
    /// po javnem naslovu, enako kot bi jo brskalnik.
    /// </summary>
    public static async Task<IResult> Status(string token, SignetMailDbContext db, IOptions<SignetMailOptions> options,
        IHttpClientFactory httpFactory, IHostEnvironment environment, CancellationToken ct)
    {
        var request = await Find(token, db, options, ct);
        if (request is null) return Results.NotFound();

        var entra = request.Platform == "google"
            ? request.GoogleAdminEmail is { Length: > 0 } && request.GoogleClientId is { Length: > 0 }
            : request.EntraTenantId is { Length: > 0 } && request.EntraClientId is { Length: > 0 };
        var certificate = PilotCertificates.PublicPath(request.Slug, options.Value, environment.ContentRootPath) is { } p && File.Exists(p);

        string state = "waiting";
        string? lastSync = null;
        try
        {
            using var client = httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            using var response = await client.GetAsync($"https://{request.Host}/health", ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                state = "ok";
                var marker = "\"lastSyncUtc\":\"";
                var i = body.IndexOf(marker, StringComparison.Ordinal);
                if (i >= 0)
                {
                    var rest = body[(i + marker.Length)..];
                    lastSync = rest[..Math.Max(0, rest.IndexOf('"'))];
                }
            }
            else
            {
                // 503 s telesom "starting" pomeni, da instanca teče, a imenika še ni prebrala (navadno manjka consent).
                state = body.Contains("starting", StringComparison.OrdinalIgnoreCase) ? "starting" : "error";
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            state = "waiting";
        }

        return Results.Ok(new { entra, certificate, instance = state, lastSync, host = request.Host });
    }
}

/// <summary>Kje na disku je javni del certifikata pilota; tja ga odloži new-pilot.sh, da ga stran lahko ponudi v prenos.</summary>
public static class PilotCertificates
{
    public static string? PublicPath(string slug, SignetMailOptions options, string contentRoot)
    {
        if (!PilotEndpoints.SlugPattern.IsMatch(slug)) return null;
        var directory = options.Pilots.CertificateDirectory;
        if (!Path.IsPathRooted(directory)) directory = Path.Combine(contentRoot, directory);
        return Path.Combine(directory, $"{slug}.cer");
    }

    public static string? Thumbprint(string slug, SignetMailOptions options, string contentRoot)
    {
        var path = PublicPath(slug, options, contentRoot);
        if (path is null || !File.Exists(path)) return null;
        try
        {
            using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificateFromFile(path);
            return certificate.Thumbprint;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
