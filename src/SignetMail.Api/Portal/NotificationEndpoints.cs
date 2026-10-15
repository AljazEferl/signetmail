using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Portal;

/// <param name="Kind">review | campaign | sync | license</param>
/// <param name="Subject">Ime podpisa ali kampanje (ali besedilo napake), za prikaz.</param>
/// <param name="Link">Pot v portalu (brez /portal).</param>
public sealed record NotificationDto(string Kind, string Subject, string? Actor, DateTime? WhenUtc, string Link);

/// <summary>
/// Obvestila v portalu: kaj čaka na prijavljeno osebo (osnutki za pregled, kampanje za potrditev) in težave, ki jih mora
/// videti lastnik (sinhronizacija imenika, licenca). Brez e-pošte: izračuna se ob vsakem ogledu.
/// </summary>
public static partial class PortalEndpoints
{
    private static void MapNotifications(RouteGroupBuilder portal) => portal.MapGet("/notifications", ListNotifications);

    private static async Task<IResult> ListNotifications(HttpContext http, SignetMailDbContext db, UserDirectory directory, TenantContext tenants,
        Licensing.LicenseService license, CancellationToken ct)
    {
        var access = Access(http);
        var items = new List<NotificationDto>();
        if (!access.HasAnyRole) return Results.Ok(items);

        bool IsAdmin(Guid organizationId) => access.RoleForOrganization(organizationId) >= PortalRole.Admin;

        var reviews = await db.Templates.AsNoTracking().Where(t => t.ReviewRequested).ToListAsync(ct);
        items.AddRange(reviews.Where(t => IsAdmin(t.OrganizationId))
            .Select(t => new NotificationDto("review", t.Name, t.ReviewRequestedBy, t.UpdatedUtc, $"/templates/{t.Id}")));

        var campaigns = await db.Campaigns.AsNoTracking().Where(c => c.ApprovedBy == null && c.Enabled).ToListAsync(ct);
        items.AddRange(campaigns.Where(c => IsAdmin(c.OrganizationId))
            .Select(c => new NotificationDto("campaign", c.Name, c.CreatedBy, c.CreatedUtc, "/campaigns")));

        if (access.IsOwner)
        {
            var state = directory.For(tenants.CurrentId);
            if (state.LastError is { } error)
            {
                items.Add(new NotificationDto("sync", error.Length > 200 ? error[..200] + "…" : error, null, state.LastSyncUtc?.UtcDateTime, "/overview"));
            }

            var status = await license.GetStatusAsync(ct);
            if (status.State != SignetMail.Core.Licensing.LicenseState.Active || status.OverLimit
                || (!status.IsBuiltInTrial && status.DaysLeft is <= 30))
            {
                items.Add(new NotificationDto("license", status.State.ToString(), null, null, "/license"));
            }
        }

        return Results.Ok(items.OrderByDescending(i => i.WhenUtc ?? DateTime.MaxValue));
    }
}
