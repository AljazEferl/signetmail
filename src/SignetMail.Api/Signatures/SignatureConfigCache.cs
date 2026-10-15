using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Portal;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using System.Collections.Concurrent;
using SignetMail.Core.Assignment;
using SignetMail.Core.Campaigns;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Vse, kar potrebuje /api/v1/signature, v pomnilniku: pravila, prevedene OBJAVLJENE verzije podpisov
/// in podedovana polja organizacij. Endpoint se kliče ob vsakem novem mailu, zato ne sme iti v bazo.
/// </summary>
public sealed record SignatureSnapshot(
    IReadOnlyList<TemplateRule> Rules,
    IReadOnlyDictionary<string, CompiledSignatureTemplate> LiveTemplates,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> OrganizationFields,
    string RootOrganizationSlug)
{
    /// <summary>Kampanje, ki se lahko vstavljo v podpise (vklopljene), po prioriteti. Okno veljavnosti se preveri ob izrisu.</summary>
    public IReadOnlyList<CampaignDefinition> Campaigns { get; init; } = [];

    /// <summary>Ciljni naslovi VSEH kampanj (tudi iztekle in izklopljene): povezave v starih mailih morajo še delovati.</summary>
    public IReadOnlyDictionary<Guid, CampaignTarget> CampaignTargets { get; init; } = new Dictionary<Guid, CampaignTarget>();
}

public sealed record CampaignTarget(string TargetUrl, string UtmCampaign);

/// <summary>
/// Posnetek se po spremembi v portalu razveljavi (<see cref="Invalidate"/>), sicer pa osveži vsakih
/// <see cref="MaxAge"/> — tako vidijo spremembo tudi ostale instance API-ja.
/// </summary>
public sealed partial class SignatureConfigCache(
    IServiceScopeFactory scopes,
    LiquidSignatureRenderer renderer,
    TimeProvider time,
    TenantContext tenants,
    ILogger<SignatureConfigCache> logger)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(60);

    private sealed class Entry
    {
        public readonly SemaphoreSlim Lock = new(1, 1);
        public (SignatureSnapshot Snapshot, DateTimeOffset LoadedAt)? Current;
    }

    // Vsak najemnik ima svoj posnetek; razveljavitev ene stranke ne vpliva na ostale.
    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();

    /// <summary>Razveljavi posnetek TRENUTNEGA najemnika.</summary>
    public void Invalidate() => EntryFor(tenants.CurrentId).Current = null;

    public void InvalidateAll()
    {
        foreach (var entry in _entries.Values)
        {
            entry.Current = null;
        }
    }

    private Entry EntryFor(Guid tenantId) => _entries.GetOrAdd(tenantId, _ => new Entry());

    public async ValueTask<SignatureSnapshot> GetAsync(CancellationToken cancellationToken = default)
    {
        var entry = EntryFor(tenants.CurrentId);
        if (entry.Current is { } fresh && time.GetUtcNow() - fresh.LoadedAt < MaxAge)
        {
            return fresh.Snapshot;
        }

        await entry.Lock.WaitAsync(cancellationToken);
        try
        {
            if (entry.Current is { } again && time.GetUtcNow() - again.LoadedAt < MaxAge)
            {
                return again.Snapshot;
            }

            var snapshot = await LoadAsync(cancellationToken);
            entry.Current = (snapshot, time.GetUtcNow());
            return snapshot;
        }
        finally
        {
            entry.Lock.Release();
        }
    }

    private async Task<SignatureSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();

        var organizations = await db.Organizations.AsNoTracking().ToListAsync(cancellationToken);
        var tree = new OrganizationTree(organizations);
        var templates = await db.Templates.AsNoTracking()
            .Where(t => t.Status == TemplateStatus.Live && t.PublishedVersion != null)
            .ToListAsync(cancellationToken);
        var templateIds = templates.Select(t => t.Id).ToList();
        var versions = await db.TemplateVersions.AsNoTracking()
            .Where(v => templateIds.Contains(v.TemplateId))
            .ToListAsync(cancellationToken);

        var live = new Dictionary<string, CompiledSignatureTemplate>(StringComparer.OrdinalIgnoreCase);
        var liveById = new Dictionary<Guid, string>();
        foreach (var template in templates)
        {
            var version = versions.FirstOrDefault(v => v.TemplateId == template.Id && v.Version == template.PublishedVersion);
            if (version is null)
            {
                continue;
            }

            try
            {
                live[template.Slug] = renderer.Compile(new SignatureTemplateSource
                {
                    Id = template.Slug,
                    NewHtml = version.NewHtml,
                    NewText = version.NewText,
                    ReplyHtml = version.ReplyHtml,
                    ReplyText = version.ReplyText,
                });
                liveById[template.Id] = template.Slug;
            }
            catch (TemplateCompilationException ex)
            {
                // Ob shranjevanju se predloge preverjajo, zato se to lahko zgodi le ob ročnem posegu v bazo.
                LogBrokenTemplate(ex, template.Slug);
            }
        }

        var orgSlugs = organizations.ToDictionary(o => o.Id, o => o.Slug);
        var rules = await db.Rules.AsNoTracking()
            .Where(r => r.Enabled)
            .OrderBy(r => r.Priority).ThenBy(r => r.CreatedUtc)
            .ToListAsync(cancellationToken);

        var coreRules = rules
            // Pravilo za izklopljen ali neobjavljen podpis se preskoči — velja naslednje.
            .Where(r => liveById.ContainsKey(r.TemplateId) && orgSlugs.ContainsKey(r.OrganizationId))
            .Select(r => new TemplateRule
            {
                RuleId = r.Id.ToString(),
                TemplateId = liveById[r.TemplateId],
                OrganizationId = orgSlugs[r.OrganizationId],
                Department = r.Department,
                CompanyName = r.CompanyName,
                UpnSuffix = r.UpnSuffix,
                UserPrincipalNames = Audience.ReadPeople(r.PeopleJson),
                GroupIds = [.. Audience.ReadGroups(r.GroupsJson).Select(g => g.Id)],
                StartsUtc = RuleSchedule.ToOffset(r.StartsUtc),
                EndsUtc = RuleSchedule.ToOffset(r.EndsUtc),
            })
            .ToList();

        var fields = organizations.ToDictionary(
            o => o.Slug,
            o => (IReadOnlyDictionary<string, string>)tree.EffectiveFields(o.Id),
            StringComparer.OrdinalIgnoreCase);

        var root = organizations.FirstOrDefault(o => o.ParentId is null)?.Slug ?? "";
        var allCampaigns = await db.Campaigns.AsNoTracking().ToListAsync(cancellationToken);
        var campaigns = allCampaigns
            .Where(c => c.Enabled && c.ApprovedBy != null)
            .OrderBy(c => c.Priority).ThenBy(c => c.CreatedUtc)
            .Select(c => new CampaignDefinition
            {
                Id = c.Id,
                Name = c.Name,
                BannerUrl = c.BannerUrl,
                TargetUrl = c.TargetUrl,
                AltText = c.AltText,
                UtmCampaign = c.UtmCampaign,
                IncludeInReplies = c.IncludeInReplies,
                Audience = new TemplateRule
                {
                    Department = c.Department,
                    CompanyName = c.CompanyName,
                    UpnSuffix = c.UpnSuffix,
                    UserPrincipalNames = Audience.ReadPeople(c.PeopleJson),
                    GroupIds = [.. Audience.ReadGroups(c.GroupsJson).Select(g => g.Id)],
                    StartsUtc = RuleSchedule.ToOffset(c.StartsUtc),
                    EndsUtc = RuleSchedule.ToOffset(c.EndsUtc),
                },
            })
            .ToList();
        var targets = allCampaigns.ToDictionary(c => c.Id, c => new CampaignTarget(c.TargetUrl, c.UtmCampaign));

        return new SignatureSnapshot(coreRules, live, fields, root) { Campaigns = campaigns, CampaignTargets = targets };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Objavljena verzija podpisa {Template} se ne prevede in je izpuščena")]
    private partial void LogBrokenTemplate(Exception exception, string template);
}
