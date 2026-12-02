using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Addin;
using SignetMail.Api.Data;
using SignetMail.Api.Portal;
using SignetMail.Api.Users;

namespace SignetMail.Api.Tenancy;

/// <summary>
/// Samopostrežni vpis stranke (SaaS): prijava z Microsoft 365 → vpis organizacije → administratorsko soglasje za branje imenika.
/// Delujejo samo v večnajemniškem načinu.
/// </summary>
public static class OnboardingEndpoints
{
    private const string Purpose = "SignetMail.Onboarding.Consent";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromHours(1);

    public static void MapOnboarding(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/onboarding");

        // Stanje organizacije prijavljenega uporabnika: ali je vpisana in ali je soglasje dano.
        group.MapGet("/status", async (HttpContext http, TenantContext tenants, TenantStore store, CancellationToken ct) =>
        {
            if (!tenants.MultiTenant)
            {
                return Results.NotFound();
            }

            var tid = TenantResolutionMiddleware.EntraTenantOf(http.User);
            var info = tid is null ? null : await store.FindByEntraAsync(tid, ct);
            return Results.Ok(new
            {
                registered = info is not null,
                name = info?.Name,
                status = info?.Status.ToString(),
                consented = info?.ConsentedUtc is not null,
            });
        }).RequireAuthorization();

        // Vpis organizacije. Prvi, ki jo vpiše, postane Lastnik.
        group.MapPost("/register", async (RegisterRequest request, HttpContext http, TenantContext tenants, TenantProvisioner provisioner,
            IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!tenants.MultiTenant)
            {
                return Results.NotFound();
            }

            // Nove stranke ni mogoče sprejeti, dokler ni znan ponudnik in ni zaključena začetna nastavitev.
            if (!options.Value.Legal.IsComplete)
            {
                return Results.Problem("Registracija še ni odprta.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            if (!request.AcceptTerms)
            {
                return Results.Problem("Za vpis je treba zaključiti začetno nastavitev (odločitev o anonimni statistiki).", statusCode: StatusCodes.Status400BadRequest);
            }

            var tid = TenantResolutionMiddleware.EntraTenantOf(http.User);
            var user = PortalUser.From(http.User);
            if (tid is null || user is null)
            {
                return Results.Problem("Prijava ni z Microsoft 365 računom organizacije.", statusCode: StatusCodes.Status400BadRequest);
            }

            var (tenant, created) = await provisioner.EnsureAsync(tid, request.CompanyName ?? "", user.Upn, options.Value.Legal.TermsVersion, ct);
            return created
                ? Results.Ok(new { registered = true, name = tenant.Name, status = tenant.Status.ToString() })
                : Results.Conflict(new { error = "already_registered", message = "Organizacija je že vpisana; prosi lastnika za dostop." });
        }).RequireAuthorization().RequireRateLimiting("register");

        // Povezava za administratorsko soglasje (Global Admin imenika stranke). Samo Lastnik.
        group.MapGet("/consent-url", async (HttpContext http, TenantContext tenants, SignetMailDbContext db, IDataProtectionProvider protection,
            IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!tenants.MultiTenant || tenants.CurrentId == Guid.Empty)
            {
                return Results.NotFound();
            }

            var user = PortalUser.From(http.User);
            if (user is null || !(await AccessContext.LoadAsync(db, user, ct)).IsOwner)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var tenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenants.CurrentId, ct);
            var state = protection.CreateProtector(Purpose).Protect($"{tenant.Id:N}|{DateTimeOffset.UtcNow.Add(StateLifetime).ToUnixTimeSeconds()}");
            var redirect = AddinEndpoints.PublicBaseUrl(http, options.Value) + "/api/onboarding/consent-callback";
            var url = $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant.EntraTenantId ?? "")}/adminconsent"
                      + $"?client_id={Uri.EscapeDataString(options.Value.Graph.ClientId ?? "")}"
                      + $"&redirect_uri={Uri.EscapeDataString(redirect)}&state={Uri.EscapeDataString(state)}";
            return Results.Ok(new { url });
        }).RequireAuthorization();

        // Microsoft vrne brskalnik sem po soglasju (ali zavrnitvi). Brez prijave; zaupamo podpisanemu stanju.
        group.MapGet("/consent-callback", async (HttpContext http, string? tenant, string? state, string? admin_consent, string? error,
            TenantContext tenants, SignetMailDbContext db, TenantStore store, IDataProtectionProvider protection,
            DirectorySyncService sync, TimeProvider time, CancellationToken ct) =>
        {
            if (!tenants.MultiTenant)
            {
                return Results.NotFound();
            }

            var tenantId = ReadState(protection, state, time);
            if (tenantId is null)
            {
                return Results.Redirect("/portal/?consent=invalid");
            }

            var row = await db.Tenants.SingleOrDefaultAsync(t => t.Id == tenantId, ct);
            if (row is null || !string.Equals(row.EntraTenantId, tenant, StringComparison.OrdinalIgnoreCase))
            {
                return Results.Redirect("/portal/?consent=invalid");
            }

            if (error is not null || !string.Equals(admin_consent, "True", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Redirect("/portal/?consent=denied");
            }

            row.ConsentedUtc = time.GetUtcNow().UtcDateTime;
            using (tenants.Use(row.Id))
            {
                db.AddAudit(TenantProvisioner.Actor, "tenant.consent", "Tenant", row.Id, null, "Administratorsko soglasje za branje imenika je dano.");
                await db.SaveChangesAsync(ct);
            }

            await store.ReloadAsync(ct);
            // Prvi prenos imenika takoj, ne šele ob naslednji uri.
            _ = Task.Run(() => sync.SyncTenantAsync(row.Id, CancellationToken.None), CancellationToken.None);
            return Results.Redirect("/portal/?consent=ok");
        }).AllowAnonymous().RequireRateLimiting("consent");
    }

    internal static Guid? ReadState(IDataProtectionProvider protection, string? state, TimeProvider time)
    {
        if (string.IsNullOrWhiteSpace(state))
        {
            return null;
        }

        try
        {
            var parts = protection.CreateProtector(Purpose).Unprotect(state).Split('|');
            if (parts.Length == 2
                && Guid.TryParseExact(parts[0], "N", out var id)
                && long.TryParse(parts[1], CultureInfo.InvariantCulture, out var expires)
                && time.GetUtcNow().ToUnixTimeSeconds() <= expires)
            {
                return id;
            }
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
        }

        return null;
    }

    public sealed record RegisterRequest(string? CompanyName, bool AcceptTerms = false);
}
