using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Activity;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Portal;

public sealed record OverviewDto(
    int DirectoryUsers,
    int UsersWithSignature,
    int PublishedSignatures,
    int Rules,
    int ActiveCampaigns,
    int ActiveAddin,
    int ActiveAgent,
    int ActiveAny,
    DateTimeOffset? LastSyncUtc,
    string? SyncError);

/// <summary>Izid ročne sinhronizacije imenika.</summary>
public sealed record SyncResultDto(DateTimeOffset? LastSyncUtc, int DirectoryUsers, string? Error);

public sealed record UserRowDto(
    string Upn,
    string DisplayName,
    string? JobTitle,
    string? Department,
    string? Signature,
    DateTime? LastAddinUtc,
    string? AddinVersion,
    DateTime? LastAgentUtc,
    string? AgentVersion);

public static partial class PortalEndpoints
{
    /// <summary>Okno, v katerem oseba šteje za "aktivno" (dobila podpis).</summary>
    private const int ActiveDays = 30;

    private static void MapOverview(RouteGroupBuilder portal)
    {
        portal.MapGet("/overview", Overview);
        portal.MapGet("/users", ListUsers);
        portal.MapPost("/directory/sync", SyncDirectory);
    }

    private static async Task<IResult> Overview(HttpContext http, UserDirectory directory, TenantContext tenants, SignatureConfigCache cache, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        if (!access.HasAnyRole) return Forbidden();

        var now = time.GetUtcNow();
        var snapshot = await cache.GetAsync(ct);
        var users = directory.All;
        var withSignature = users.Count(u => SignatureService.Select(snapshot, u, now) is not null);

        var since = now.UtcDateTime.AddDays(-ActiveDays);
        var recent = await db.ClientActivity.AsNoTracking()
            .Where(a => a.LastSeenUtc >= since)
            .Select(a => new { a.Upn, a.Channel })
            .ToListAsync(ct);

        var state = directory.For(tenants.CurrentId);
        return Results.Ok(new OverviewDto(
            users.Count,
            withSignature,
            snapshot.LiveTemplates.Count,
            snapshot.Rules.Count,
            snapshot.Campaigns.Count(c => c.Audience.IsActiveAt(now)),
            recent.Where(a => a.Channel == ClientActivityRecorder.AddinChannel).Select(a => a.Upn).Distinct().Count(),
            recent.Where(a => a.Channel == ClientActivityRecorder.AgentChannel).Select(a => a.Upn).Distinct().Count(),
            recent.Select(a => a.Upn).Distinct().Count(),
            state.LastSyncUtc,
            access.IsOwner ? state.LastError : null));
    }

    /// <summary>
    /// Takoj prebere imenik, namesto da bi skrbnik čakal na redno sinhronizacijo.
    /// Potrebno, ko se v imeniku spremeni naziv ali telefon in mora biti sprememba v podpisu vidna zdaj.
    /// </summary>
    private static async Task<IResult> SyncDirectory(HttpContext http, DirectorySyncService sync, UserDirectory directory,
        ManualSyncThrottle throttle, TenantContext tenants, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var isAdmin = access.IsOwner || access.Tree.All.Any(o => access.RoleForOrganization(o.Id) >= PortalRole.Admin);
        if (!isAdmin) return Forbidden("Imenik sinhronizira Admin.");

        var tenantId = tenants.CurrentId;
        if (!throttle.TryEnter(tenantId, out var retryAfter))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            http.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Problem(StatusCodes.Status429TooManyRequests, $"Imenik je bil pravkar sinhroniziran. Poskusite znova čez {seconds} s.");
        }

        await sync.SyncTenantAsync(tenantId, ct);

        var state = directory.For(tenantId);
        db.AddAudit(access.User.Upn, "directory.sync", "Directory", null, null,
            state.LastError is null
                ? $"Ročna sinhronizacija imenika: {directory.All.Count} oseb."
                : $"Ročna sinhronizacija imenika ni uspela: {state.LastError}");
        await db.SaveChangesAsync(ct);

        return Results.Ok(new SyncResultDto(state.LastSyncUtc, directory.All.Count, state.LastError));
    }

    /// <summary>Osebe iz imenika s podpisom in zadnjo aktivnostjo po kanalu (kot "Users" pri drugih orodjih).</summary>
    private static async Task<IResult> ListUsers(string? search, string? filter, int? take, HttpContext http, UserDirectory directory, SignatureConfigCache cache, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var isAdmin = access.IsOwner || access.Tree.All.Any(o => access.RoleForOrganization(o.Id) >= PortalRole.Admin);
        if (!isAdmin) return Forbidden("Seznam uporabnikov vidi Admin.");

        var now = time.GetUtcNow();
        var snapshot = await cache.GetAsync(ct);
        var term = search?.Trim();
        var people = directory.All.AsEnumerable();
        if (!string.IsNullOrEmpty(term))
        {
            people = people.Where(u =>
                u.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || u.UserPrincipalName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (u.Department?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                || (u.JobTitle?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var activity = (await db.ClientActivity.AsNoTracking().ToListAsync(ct))
            .GroupBy(a => a.Upn, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var names = await db.Templates.AsNoTracking().Where(t => t.Slug != null).Select(t => new { t.Slug, t.Name }).ToListAsync(ct);
        var templateNames = names.GroupBy(t => t.Slug, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

        var since = now.UtcDateTime.AddDays(-ActiveDays);
        var rows = people
            .Select(u =>
            {
                var selection = SignatureService.Select(snapshot, u, now);
                var seen = activity.GetValueOrDefault(u.UserPrincipalName) ?? [];
                var addin = seen.FirstOrDefault(a => a.Channel == ClientActivityRecorder.AddinChannel);
                var agent = seen.FirstOrDefault(a => a.Channel == ClientActivityRecorder.AgentChannel);
                return new UserRowDto(
                    u.UserPrincipalName, u.DisplayName, u.JobTitle, u.Department,
                    selection is null ? null : templateNames.GetValueOrDefault(selection.TemplateId, selection.TemplateId),
                    addin?.LastSeenUtc, addin?.ClientVersion, agent?.LastSeenUtc, agent?.ClientVersion);
            })
            .Where(r => filter switch
            {
                // Brez podpisa: nobeno pravilo. Neaktivni: imajo podpis, a ga v zadnjih 30 dneh niso dobili (add-in ali agent ne deluje).
                "nosignature" => r.Signature is null,
                "inactive" => r.Signature is not null && !(r.LastAddinUtc >= since || r.LastAgentUtc >= since),
                _ => true,
            })
            .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Take(Math.Clamp(take ?? 200, 1, 1000))
            .ToList();

        return Results.Ok(rows);
    }
}
