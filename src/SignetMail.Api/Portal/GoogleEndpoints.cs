using SignetMail.Api.Data;
using SignetMail.Api.Google;
using SignetMail.Api.Users;

namespace SignetMail.Api.Portal;

public sealed record GoogleStatusDto(
    bool Configured,
    bool PushEnabled,
    string? AdminEmail,
    DateTimeOffset? LastRunUtc,
    int Pushed,
    int Unchanged,
    int Skipped,
    int Failed,
    IReadOnlyList<string> Errors);

public static partial class PortalEndpoints
{
    private static void MapGoogle(RouteGroupBuilder portal)
    {
        portal.MapGet("/google", (HttpContext http, IServiceProvider services, Microsoft.Extensions.Options.IOptions<SignetMailOptions> options) =>
        {
            if (!Access(http).HasAnyRole)
            {
                return Forbidden();
            }

            return Results.Ok(Describe(services, options.Value));
        });

        portal.MapPost("/google/push", async (HttpContext http, IServiceProvider services, Microsoft.Extensions.Options.IOptions<SignetMailOptions> options, SignetMailDbContext db, CancellationToken ct, bool force = false) =>
        {
            if (!Access(http).IsOwner)
            {
                return Forbidden("Podpise v Gmail lahko ročno potisne samo lastnik.");
            }

            if (services.GetService<GmailSignaturePublisher>() is not { } publisher)
            {
                return Problem(400, "Google Workspace ni nastavljen (SignetMail:Directory:Source = Google).");
            }

            // Ročno potiskanje najprej prebere imenik: skrbnik, ki je ravnokar popravil telefon ali naziv v Googlu,
            // pričakuje novo vrednost takoj, ne šele po naslednji periodični sinhronizaciji (privzeto 60 min).
            // Ob napaki ostanejo zadnji podatki (SyncTenantAsync napako zabeleži), potiskanje vseeno teče.
            if (services.GetService<DirectorySyncService>() is { } sync
                && services.GetService<SignetMail.Api.Tenancy.TenantContext>() is { } tenants)
            {
                await sync.SyncTenantAsync(tenants.DefaultId, ct);
            }

            var result = await publisher.PushAllAsync(ct, force);
            db.AddAudit(Actor(Access(http)), "google.push", "Google", null, null,
                $"Gmail signatures pushed manually{(force ? " (overwrite all)" : "")}: updated {result.Pushed}, unchanged {result.Unchanged}, no signature {result.Skipped}, failed {result.Failed}.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(Describe(services, options.Value));
        });
    }

    private static GoogleStatusDto Describe(IServiceProvider services, SignetMailOptions options)
    {
        var publisher = services.GetService<GmailSignaturePublisher>();
        if (publisher is null)
        {
            return new GoogleStatusDto(false, false, null, null, 0, 0, 0, 0, []);
        }

        var s = publisher.Status;
        return new GoogleStatusDto(true, s.Enabled, options.Google.AdminEmail, s.LastRunUtc, s.Pushed, s.Unchanged, s.Skipped, s.Failed, s.Errors);
    }
}
