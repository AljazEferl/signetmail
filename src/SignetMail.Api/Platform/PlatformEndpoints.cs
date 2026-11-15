using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Api.Portal;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Platform;

public sealed record PlatformTenantDto(
    Guid Id, string Name, string EntraTenantId, string? PrimaryDomain, string Status, DateTime CreatedUtc, DateTime? ConsentedUtc,
    LicenseDto License, int DirectoryUsers, DateTimeOffset? LastSyncUtc, string? LastError, bool IsDefault);

public sealed record SetStatusInput(string? Status);

public sealed record ExtendTrialInput(int Days);

/// <param name="Status">new | approved | live | rejected</param>
public sealed record PilotRequestDto(Guid Id, string Slug, string Host, string Company, string Domain, string ContactName,
    string ContactEmail, DateTime TermsAcceptedUtc, string TermsVersion, string? EntraTenantId, string? EntraClientId,
    string Status, DateTime CreatedUtc, string? Note);

public sealed record PilotDecisionInput(string? Note);

/// <summary>
/// Konzola ponudnika (SaaS): seznam strank, ustavitev, podaljšanje preizkusa, licenčni ključ.
/// Dostop imajo samo skrbniki storitve (<see cref="PlatformOptions.Admins"/>), prijavljeni v imenik ponudnika.
/// </summary>
public static class PlatformEndpoints
{
    public static bool IsPlatformAdmin(HttpContext http, TenantContext tenants, SignetMailOptions options)
    {
        var user = PortalUser.From(http.User);
        return user is not null
            && tenants.CurrentId == tenants.DefaultId
            && options.Platform.Admins.Any(a => string.Equals(a.Trim(), user.Upn, StringComparison.OrdinalIgnoreCase));
    }

    public static void MapPlatform(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/platform").RequireAuthorization();

        group.MapGet("/tenants", async (HttpContext http, TenantContext tenants, SignetMailDbContext db, LicenseService license,
            UserDirectory directory, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var rows = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
            var result = new List<PlatformTenantDto>();
            foreach (var t in rows)
            {
                var state = directory.For(t.Id);
                result.Add(new PlatformTenantDto(
                    t.Id, t.Name, t.EntraTenantId ?? "", t.PrimaryDomain, t.Status.ToString(), t.CreatedUtc, t.ConsentedUtc,
                    LicenseDto.From(await license.GetStatusForAsync(t.Id, ct)),
                    state.Count, state.LastSyncUtc, state.LastError, t.Id == tenants.DefaultId));
            }

            return Results.Ok(result);
        });

        group.MapPost("/tenants/{id:guid}/status", async (Guid id, SetStatusInput input, HttpContext http, TenantContext tenants,
            SignetMailDbContext db, TenantStore store, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!Enum.TryParse<TenantStatus>(input.Status, ignoreCase: true, out var status))
            {
                return Results.Problem("Status mora biti Active ali Suspended.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (id == tenants.DefaultId && status != TenantStatus.Active)
            {
                return Results.Problem("Najemnika ponudnika ni mogoče ustaviti.", statusCode: StatusCodes.Status400BadRequest);
            }

            var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == id, ct);
            if (tenant is null)
            {
                return Results.NotFound();
            }

            tenant.Status = status;
            using (tenants.Use(id))
            {
                db.AddAudit($"platform:{PortalUser.From(http.User)!.Upn}", "tenant.status", "Tenant", id, null, $"Status: {status}");
                await db.SaveChangesAsync(ct);
            }

            await store.ReloadAsync(ct);
            return Results.NoContent();
        });

        // Trajni izbris stranke (samo ustavljena ali čakajoča, ime je treba potrditi).
        group.MapDelete("/tenants/{id:guid}", async (Guid id, string? confirm, HttpContext http, TenantContext tenants,
            SignetMailDbContext db, TenantEraser eraser, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (id == tenants.DefaultId)
            {
                return Results.Problem("Najemnika ponudnika ni mogoče izbrisati.", statusCode: StatusCodes.Status400BadRequest);
            }

            var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct);
            if (tenant is null)
            {
                return Results.NotFound();
            }

            if (tenant.Status == TenantStatus.Active)
            {
                return Results.Problem("Najprej ustavite stranko.", statusCode: StatusCodes.Status409Conflict);
            }

            if (!string.Equals(confirm, tenant.Name, StringComparison.Ordinal))
            {
                return Results.Problem("Za izbris vpišite točno ime stranke (parameter confirm).", statusCode: StatusCodes.Status400BadRequest);
            }

            await eraser.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        group.MapPost("/tenants/{id:guid}/trial", async (Guid id, ExtendTrialInput input, HttpContext http, TenantContext tenants,
            SignetMailDbContext db, LicenseService license, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (input.Days is < 1 or > 365)
            {
                return Results.Problem("Število dni mora biti med 1 in 365.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (!await db.Tenants.AnyAsync(t => t.Id == id, ct))
            {
                return Results.NotFound();
            }

            await license.ExtendTrialAsync(id, input.Days, ct);
            using (tenants.Use(id))
            {
                db.AddAudit($"platform:{PortalUser.From(http.User)!.Upn}", "license.trial", "Tenant", id, null, $"Preizkus podaljšan: še {input.Days} dni od zdaj.");
                await db.SaveChangesAsync(ct);
            }

            return Results.NoContent();
        });

        group.MapPut("/tenants/{id:guid}/license", async (Guid id, LicenseKeyInput input, HttpContext http, TenantContext tenants,
            SignetMailDbContext db, LicenseService license, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!await db.Tenants.AnyAsync(t => t.Id == id, ct))
            {
                return Results.NotFound();
            }

            var (claims, error) = await license.ApplyKeyForAsync(id, input.Key, ct);
            if (claims is null)
            {
                return Results.Problem(error, statusCode: StatusCodes.Status400BadRequest);
            }

            using (tenants.Use(id))
            {
                db.AddAudit($"platform:{PortalUser.From(http.User)!.Upn}", "license.apply", "Tenant", id, null, $"Licenčni ključ za {claims.Customer} uveljavljen.");
                await db.SaveChangesAsync(ct);
            }

            return Results.NoContent();
        });

        // Prijave podjetij na pilot: ponudnik jih pregleda in potrdi. Potrditev ne zažene ničesar sama —
        // instanco zažene new-pilot.sh na strežniku, kar je namerno: tam je tudi odločitev o pogodbi.
        group.MapGet("/pilot-requests", async (HttpContext http, TenantContext tenants, SignetMailDbContext db,
            IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.NotFound();
            }

            var rows = await db.PilotRequests.AsNoTracking().OrderByDescending(r => r.CreatedUtc).Take(200).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new PilotRequestDto(r.Id, r.Slug, r.Host, r.Company, r.Domain, r.ContactName,
                r.ContactEmail, r.TermsAcceptedUtc, r.TermsVersion, r.EntraTenantId, r.EntraClientId,
                r.Status.ToString().ToLowerInvariant(), r.CreatedUtc, r.Note)));
        });

        group.MapPost("/pilot-requests/{id:guid}/{decision}", async (Guid id, string decision, PilotDecisionInput? input,
            HttpContext http, TenantContext tenants, SignetMailDbContext db, IOptions<SignetMailOptions> options,
            TimeProvider time, CancellationToken ct) =>
        {
            if (!IsPlatformAdmin(http, tenants, options.Value))
            {
                return Results.NotFound();
            }

            var status = decision switch
            {
                "approve" => PilotRequestStatus.Approved,
                "reject" => PilotRequestStatus.Rejected,
                "live" => PilotRequestStatus.Live,
                _ => (PilotRequestStatus?)null,
            };
            if (status is null) return Results.NotFound();

            var request = await db.PilotRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (request is null) return Results.NotFound();

            request.Status = status.Value;
            request.DecidedUtc = time.GetUtcNow().UtcDateTime;
            if (!string.IsNullOrWhiteSpace(input?.Note)) request.Note = input.Note.Trim();
            db.AddAudit($"platform:{PortalUser.From(http.User)!.Upn}", $"pilot.{decision}", "PilotRequest", id, null,
                $"{request.Company} ({request.Host})");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
