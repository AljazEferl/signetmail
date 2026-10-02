using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;
using SignetMail.Core.Campaigns;

namespace SignetMail.Api.Portal;

public sealed record CampaignDto(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    string Name,
    string BannerUrl,
    string TargetUrl,
    string AltText,
    string UtmCampaign,
    bool IncludeInReplies,
    int Priority,
    bool Enabled,
    string? Department,
    string? CompanyName,
    string? UpnSuffix,
    DateTime? StartsUtc,
    DateTime? EndsUtc,
    string State,
    bool CanEdit,
    long Served,
    long Clicks,
    string? ApprovedBy = null,
    bool CanApprove = false,
    bool CanDelete = false,
    IReadOnlyList<string>? People = null,
    IReadOnlyList<AudienceGroup>? Groups = null);

public sealed record CampaignInput(
    string Name,
    string BannerUrl,
    string TargetUrl,
    string AltText,
    string? UtmCampaign = null,
    bool IncludeInReplies = false,
    int? Priority = null,
    bool Enabled = true,
    string? Department = null,
    string? CompanyName = null,
    string? UpnSuffix = null,
    DateTime? StartsUtc = null,
    DateTime? EndsUtc = null,
    IReadOnlyList<string>? People = null,
    IReadOnlyList<AudienceGroup>? Groups = null);

public sealed record CampaignDayDto(string Day, long Served, long Clicks);

public sealed record CampaignStatsDto(Guid Id, string Name, long Served, long Clicks, IReadOnlyList<CampaignDayDto> Days);

public static partial class PortalEndpoints
{
    private static void MapCampaigns(RouteGroupBuilder portal)
    {
        portal.MapGet("/campaigns", ListCampaigns);
        portal.MapPost("/organizations/{id:guid}/campaigns", CreateCampaign);
        portal.MapPut("/campaigns/{id:guid}", UpdateCampaign);
        portal.MapDelete("/campaigns/{id:guid}", DeleteCampaign);
        portal.MapPost("/campaigns/{id:guid}/approve", ApproveCampaign);
        portal.MapGet("/campaigns/{id:guid}/stats", CampaignStats);
        portal.MapGet("/campaigns/{id:guid}/stats.csv", CampaignStatsCsv);
    }

    public const string CampaignPending = "Pending";
    public const string CampaignActive = "Active";
    public const string CampaignScheduled = "Scheduled";
    public const string CampaignEnded = "Ended";
    public const string CampaignDisabled = "Disabled";

    private static string CampaignState(Campaign c, DateTimeOffset now)
    {
        if (RuleSchedule.ToOffset(c.EndsUtc) is { } end && end <= now) return CampaignEnded;
        if (c.ApprovedBy is null) return CampaignPending;
        if (!c.Enabled) return CampaignDisabled;
        if (RuleSchedule.ToOffset(c.StartsUtc) is { } start && start > now) return CampaignScheduled;
        return CampaignActive;
    }

    private static async Task<IResult> ListCampaigns(HttpContext http, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var now = time.GetUtcNow();
        var visible = access.VisibleOrganizations();
        var campaigns = (await db.Campaigns.AsNoTracking().ToListAsync(ct))
            .Where(c => visible.Contains(c.OrganizationId) && access.RoleForOrganization(c.OrganizationId) >= PortalRole.Viewer)
            .OrderBy(c => c.Priority).ThenBy(c => c.CreatedUtc)
            .ToList();
        var ids = campaigns.Select(c => c.Id).ToList();
        var totals = (await db.CampaignStats.AsNoTracking().Where(s => ids.Contains(s.CampaignId)).ToListAsync(ct))
            .GroupBy(s => s.CampaignId)
            .ToDictionary(g => g.Key, g => (Served: g.Sum(s => s.Served), Clicks: g.Sum(s => s.Clicks)));

        return Results.Ok(campaigns.Select(c =>
        {
            var (served, clicks) = totals.GetValueOrDefault(c.Id);
            return new CampaignDto(
                c.Id, c.OrganizationId, access.Tree.Find(c.OrganizationId)?.Name ?? "?", c.Name, c.BannerUrl, c.TargetUrl, c.AltText,
                c.UtmCampaign, c.IncludeInReplies, c.Priority, c.Enabled, c.Department, c.CompanyName, c.UpnSuffix,
                RuleSchedule.AsUtc(c.StartsUtc), RuleSchedule.AsUtc(c.EndsUtc), CampaignState(c, now),
                access.RoleForOrganization(c.OrganizationId) >= PortalRole.Editor, served, clicks,
                c.ApprovedBy, access.RoleForOrganization(c.OrganizationId) >= PortalRole.Admin,
                access.RoleForOrganization(c.OrganizationId) >= PortalRole.Admin || (c.ApprovedBy is null && access.RoleForOrganization(c.OrganizationId) >= PortalRole.Editor),
                Audience.ReadPeople(c.PeopleJson), Audience.ReadGroups(c.GroupsJson));
        }));
    }

    private static string? ValidateCampaign(CampaignInput input, TimeProvider time)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 200) return "Ime kampanje je obvezno (največ 200 znakov).";
        if (string.IsNullOrWhiteSpace(input.AltText) || input.AltText.Trim().Length > 200) return "Nadomestno besedilo pasice je obvezno (največ 200 znakov); prikaže se, kadar slika ni naložena.";
        if (!CampaignLinks.IsAcceptableUrl(input.BannerUrl)) return "Naslov slike pasice mora biti polni naslov https://.";
        if (!CampaignLinks.IsAcceptableUrl(input.TargetUrl)) return "Ciljni naslov mora biti polni naslov https://.";
        if (input.UtmCampaign is { Length: > 0 } utm && !UtmPattern().IsMatch(utm)) return "Oznaka utm_campaign sme vsebovati samo male črke, številke, - in _ (največ 64 znakov).";
        if (Audience.Validate(input.People, input.Groups) is { } invalidAudience) return invalidAudience;
        return RuleSchedule.Validate(input.StartsUtc, input.EndsUtc, input.Enabled, time.GetUtcNow());
    }

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,63}$")]
    private static partial System.Text.RegularExpressions.Regex UtmPattern();

    private static void Apply(Campaign c, CampaignInput input)
    {
        c.Name = input.Name.Trim();
        c.BannerUrl = input.BannerUrl.Trim();
        c.TargetUrl = input.TargetUrl.Trim();
        c.AltText = input.AltText.Trim();
        c.UtmCampaign = Blank(input.UtmCampaign) ?? (CampaignLinks.Slugify(c.Name) is { Length: > 0 } slug ? slug : "kampanja");
        c.IncludeInReplies = input.IncludeInReplies;
        c.Enabled = input.Enabled;
        c.Department = Blank(input.Department);
        c.CompanyName = Blank(input.CompanyName);
        c.UpnSuffix = Blank(input.UpnSuffix);
        c.PeopleJson = Audience.WritePeople(input.People);
        c.GroupsJson = Audience.WriteGroups(input.Groups);
        c.StartsUtc = RuleSchedule.AsUtc(input.StartsUtc);
        c.EndsUtc = RuleSchedule.AsUtc(input.EndsUtc);
    }

    private static async Task<IResult> CreateCampaign(Guid id, CampaignInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, SignetMail.Api.Users.GroupMembershipService membership, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        if (access.Tree.Find(id) is null) return Problem(404, "Organizacija ne obstaja.");
        var role = access.RoleForOrganization(id);
        if (role < PortalRole.Editor) return Forbidden("Kampanje pripravlja Editor ali Admin organizacije.");
        if (ValidateCampaign(input, time) is { } error) return Problem(400, error);

        var campaign = new Campaign
        {
            OrganizationId = id,
            Priority = input.Priority ?? ((await db.Campaigns.MaxAsync(c => (int?)c.Priority, ct) ?? 0) + 10),
            CreatedBy = Actor(access),
        };
        Apply(campaign, input);
        // Admin kampanjo takoj potrdi; Editorjeva čaka na Adminovo potrditev in se do takrat ne vstavlja v podpise.
        if (role >= PortalRole.Admin)
        {
            campaign.ApprovedBy = Actor(access);
            campaign.ApprovedUtc = time.GetUtcNow().UtcDateTime;
        }

        db.Campaigns.Add(campaign);
        db.AddAudit(Actor(access), "campaign.create", "Campaign", campaign.Id, id,
            $"New campaign {campaign.Name}{AudienceSummary(campaign.PeopleJson, campaign.GroupsJson)}{ScheduleText(campaign)}{(campaign.ApprovedBy is null ? " (awaiting approval)" : "")}");
        await db.SaveChangesAsync(ct);
        await membership.RefreshAsync(ct);
        cache.Invalidate();
        return Results.Created($"/api/portal/campaigns/{campaign.Id}", new { campaign.Id });
    }

    private static async Task<IResult> UpdateCampaign(Guid id, CampaignInput input, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, SignetMail.Api.Users.GroupMembershipService membership, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var campaign = await db.Campaigns.FindAsync([id], ct);
        if (campaign is null) return Problem(404, "Kampanja ne obstaja.");
        var role = access.RoleForOrganization(campaign.OrganizationId);
        if (role < PortalRole.Editor) return Forbidden("Kampanje ureja Editor ali Admin organizacije.");
        if (ValidateCampaign(input, time) is { } error) return Problem(400, error);

        Apply(campaign, input);
        campaign.Priority = input.Priority ?? campaign.Priority;
        // Editorjeva sprememba razveljavi potrditev: nova vsebina mora skozi Admina, preden gre med podpise.
        var revoked = role < PortalRole.Admin && campaign.ApprovedBy is not null;
        if (role < PortalRole.Admin)
        {
            campaign.ApprovedBy = null;
            campaign.ApprovedUtc = null;
        }

        db.AddAudit(Actor(access), "campaign.update", "Campaign", id, campaign.OrganizationId,
            $"Updated campaign {campaign.Name}{AudienceSummary(campaign.PeopleJson, campaign.GroupsJson)}{ScheduleText(campaign)}{(revoked ? " (approval revoked, awaiting Admin)" : "")}");
        await db.SaveChangesAsync(ct);
        await membership.RefreshAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteCampaign(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, CancellationToken ct)
    {
        var access = Access(http);
        var campaign = await db.Campaigns.FindAsync([id], ct);
        if (campaign is null) return Problem(404, "Kampanja ne obstaja.");
        var role = access.RoleForOrganization(campaign.OrganizationId);
        if (role < PortalRole.Admin && !(role >= PortalRole.Editor && campaign.ApprovedBy is null))
        {
            return Forbidden("Potrjeno kampanjo izbriše Admin; Editor lahko briše samo kampanje, ki čakajo na potrditev.");
        }

        db.CampaignStats.RemoveRange(db.CampaignStats.Where(s => s.CampaignId == id));
        db.Campaigns.Remove(campaign);
        db.AddAudit(Actor(access), "campaign.delete", "Campaign", id, campaign.OrganizationId, $"Deleted campaign {campaign.Name} (including its statistics)");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static async Task<IResult> ApproveCampaign(Guid id, HttpContext http, SignetMailDbContext db, SignatureConfigCache cache, TimeProvider time, CancellationToken ct)
    {
        var access = Access(http);
        var campaign = await db.Campaigns.FindAsync([id], ct);
        if (campaign is null) return Problem(404, "Kampanja ne obstaja.");
        if (access.RoleForOrganization(campaign.OrganizationId) < PortalRole.Admin) return Forbidden("Kampanjo potrdi Admin organizacije.");
        if (campaign.ApprovedBy is not null) return Results.NoContent();

        campaign.ApprovedBy = Actor(access);
        campaign.ApprovedUtc = time.GetUtcNow().UtcDateTime;
        db.AddAudit(Actor(access), "campaign.approve", "Campaign", id, campaign.OrganizationId, $"Approved campaign {campaign.Name} (prepared by {campaign.CreatedBy})");
        await db.SaveChangesAsync(ct);
        cache.Invalidate();
        return Results.NoContent();
    }

    private static string ScheduleText(Campaign c) =>
        c.StartsUtc is null && c.EndsUtc is null
            ? ""
            : $", valid {(c.StartsUtc is { } s ? $"from {s:yyyy-MM-dd HH:mm} UTC" : "from the beginning")} {(c.EndsUtc is { } e ? $"until {e:yyyy-MM-dd HH:mm} UTC" : "with no end")}";

    private static async Task<(Campaign? Campaign, IResult? Error)> ReadableCampaign(Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct)
    {
        var access = Access(http);
        var campaign = await db.Campaigns.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (campaign is null) return (null, Problem(404, "Kampanja ne obstaja."));
        if (access.RoleForOrganization(campaign.OrganizationId) < PortalRole.Viewer) return (null, Forbidden());
        return (campaign, null);
    }

    private static async Task<List<CampaignDayDto>> LoadDays(Guid id, int days, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var since = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-(Math.Clamp(days, 1, 730) - 1));
        var rows = await db.CampaignStats.AsNoTracking().Where(s => s.CampaignId == id && s.Day >= since).ToListAsync(ct);
        return rows.OrderBy(r => r.Day)
            .Select(r => new CampaignDayDto(r.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Served, r.Clicks))
            .ToList();
    }

    private static async Task<IResult> CampaignStats(Guid id, int? days, HttpContext http, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (campaign, error) = await ReadableCampaign(id, http, db, ct);
        if (error is not null) return error;

        // Skupni seštevek je skozi ves čas, graf pa samo zadnjih N dni.
        var all = await db.CampaignStats.AsNoTracking().Where(s => s.CampaignId == id).ToListAsync(ct);
        return Results.Ok(new CampaignStatsDto(id, campaign!.Name, all.Sum(s => s.Served), all.Sum(s => s.Clicks), await LoadDays(id, days ?? 90, db, time, ct)));
    }

    private static async Task<IResult> CampaignStatsCsv(Guid id, HttpContext http, SignetMailDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (campaign, error) = await ReadableCampaign(id, http, db, ct);
        if (error is not null) return error;

        var builder = new StringBuilder("day,served,clicks,ctr\n");
        foreach (var d in await LoadDays(id, 730, db, time, ct))
        {
            var ctr = d.Served > 0 ? ((double)d.Clicks / d.Served).ToString("0.0000", CultureInfo.InvariantCulture) : "";
            builder.Append(CultureInfo.InvariantCulture, $"{d.Day},{d.Served},{d.Clicks},{ctr}\n");
        }

        var fileName = $"{CampaignLinks.Slugify(campaign!.Name)}-stats.csv";
        return Results.File(Encoding.UTF8.GetBytes(builder.ToString()), "text/csv; charset=utf-8", fileName);
    }
}
