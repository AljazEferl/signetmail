using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Core.Licensing;

namespace SignetMail.Api.Portal;

public sealed record LicenseDto(
    string State,
    string Kind,
    bool BuiltInTrial,
    string Customer,
    DateTimeOffset? ExpiresUtc,
    int? DaysLeft,
    int MaxUsers,
    int ActiveUsers,
    bool OverLimit,
    bool WritesAllowed,
    bool VerificationAvailable,
    int GraceDays,
    bool ProFeatures,
    int FreeUsers)
{
    public static LicenseDto From(LicenseStatus s) => new(
        s.State.ToString(), s.Kind.ToString(), s.IsBuiltInTrial, s.Customer, s.ExpiresUtc, s.DaysLeft, s.MaxUsers, s.ActiveUsers,
        s.OverLimit, s.WritesAllowed, s.KeyConfigured, LicenseEvaluator.GraceDays, s.ProFeatures, LicenseEvaluator.FreeUsers);
}

public sealed record LicenseKeyInput(string? Key);

public static partial class PortalEndpoints
{
    /// <summary>Poti, ki ostanejo dovoljene tudi, ko je licenca potekla: predogledi, izklop podpisa (varnostno stikalo), dostopi, licenca.</summary>
    private static readonly string[] AlwaysAllowedSuffixes = ["/preview", "/disable", "/import"];

    /// <summary>
    /// Funkcije Pro: nad brezplačno mejo brez licence ni novih ali spremenjenih kampanj, novih povezav z UI ter strani
    /// Pregled in Uporabniki. Obstoječe kampanje in povezave delujejo naprej.
    /// </summary>
    private static bool IsProFeature(HttpRequest request)
    {
        var path = request.Path;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            return path.StartsWithSegments("/api/portal/overview") || path.StartsWithSegments("/api/portal/users");
        }

        if (HttpMethods.IsDelete(request.Method)) return false; // brisanje ostane dovoljeno
        return path.StartsWithSegments("/api/portal/campaigns")
            || (path.StartsWithSegments("/api/portal/organizations") && path.Value?.EndsWith("/campaigns", StringComparison.OrdinalIgnoreCase) == true)
            || path.StartsWithSegments("/api/portal/connections/tokens");
    }

    private static bool IsAllowedWithoutLicense(PathString path) =>
        path.StartsWithSegments("/api/portal/license")
        || path.StartsWithSegments("/api/portal/access")
        || path.StartsWithSegments("/api/portal/connections")
        || AlwaysAllowedSuffixes.Any(s => path.Value?.EndsWith(s, StringComparison.OrdinalIgnoreCase) == true);

    private static void MapLicense(RouteGroupBuilder portal)
    {
        portal.MapGet("/license", async (HttpContext http, LicenseService license, CancellationToken ct) =>
        {
            if (!Access(http).HasAnyRole)
            {
                return Forbidden();
            }

            return Results.Ok(LicenseDto.From(await license.GetStatusAsync(ct)));
        });

        portal.MapPut("/license", async (LicenseKeyInput input, HttpContext http, LicenseService license, SignetMailDbContext db, CancellationToken ct) =>
        {
            var access = Access(http);
            if (!access.IsOwner)
            {
                return Forbidden("The license can only be changed by an Owner.");
            }

            var (claims, error) = await license.ApplyKeyAsync(input.Key, ct);
            if (claims is null)
            {
                return Problem(400, error ?? "Invalid license key.");
            }

            db.AddAudit(Actor(access), "license.apply", "License", null, null,
                $"License key applied: {claims.Kind}, customer {claims.Customer}, users {(claims.MaxUsers == 0 ? "unlimited" : claims.MaxUsers)}, " +
                $"expires {(claims.ExpiresUtc is { } e ? e.ToString("yyyy-MM-dd") : "never")} (id {claims.Id})");
            await db.SaveChangesAsync(ct);
            return Results.Ok(LicenseDto.From(await license.GetStatusAsync(ct)));
        });
    }
}
