using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Signatures;

namespace SignetMail.Api.Data;

/// <summary>
/// Ob zagonu: ustvari shemo, ob prvem zagonu napolni bazo iz obstoječe konfiguracije
/// (predloge iz mape, Organization/Organizations, Rules) in zagotovi lastnike iz SignetMail:Portal:Owners.
/// </summary>
public sealed partial class DatabaseInitializer(
    SignetMailDbContext db,
    IOptions<SignetMailOptions> options,
    IServiceProvider services,
    ILogger<DatabaseInitializer> logger)
{
    public const string SystemActor = "system";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await AddMissingColumnsAsync(cancellationToken);

        if (!await db.Organizations.AnyAsync(cancellationToken))
        {
            await SeedFromConfigurationAsync(cancellationToken);
        }

        await EnsureOwnersAsync(cancellationToken);
    }

    /// <summary>
    /// Shema nastane z EnsureCreated (brez migracij), ki obstoječim bazam ne doda novih stolpcev.
    /// Zato jih ob zagonu dodamo sami (idempotentno), da nadgradnja ne zahteva izbrisa baze.
    /// </summary>
    private async Task AddMissingColumnsAsync(CancellationToken cancellationToken)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        string[] columns = ["StartsUtc", "EndsUtc"];

        if (postgres)
        {
            foreach (var column in columns)
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"ALTER TABLE \"Rules\" ADD COLUMN IF NOT EXISTS \"{column}\" timestamp with time zone NULL", cancellationToken);
            }

            return;
        }

        var existing = await db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Rules')")
            .ToListAsync(cancellationToken);
        foreach (var column in columns.Where(c => !existing.Contains(c, StringComparer.OrdinalIgnoreCase)))
        {
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"Rules\" ADD COLUMN \"{column}\" TEXT NULL", cancellationToken);
        }
    }

    private async Task SeedFromConfigurationAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        // Mapa s predlogami se prebere samo tu — kasneje so predloge v bazi.
        var catalog = services.GetRequiredService<TemplateCatalog>();

        var errors = ConfigurationValidator.Validate(settings, catalog.TemplateIds);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Napaka v konfiguraciji SignetMail (začetno polnjenje baze):" + Environment.NewLine + string.Join(Environment.NewLine, errors));
        }

        var root = new Organization
        {
            Slug = settings.Portal.RootOrganizationSlug,
            Name = settings.Organization.GetValueOrDefault("name") is { Length: > 0 } name ? name : "Organizacija",
        };
        root.SetFields(settings.Organization);
        db.Organizations.Add(root);

        var organizationsBySlug = new Dictionary<string, Organization>(StringComparer.OrdinalIgnoreCase) { [root.Slug] = root };
        foreach (var (slug, fields) in settings.Organizations)
        {
            var child = new Organization
            {
                Slug = slug.Trim().ToLowerInvariant(),
                Name = fields.GetValueOrDefault("name") is { Length: > 0 } childName ? childName : slug,
                ParentId = root.Id,
            };
            child.SetFields(fields);
            db.Organizations.Add(child);
            organizationsBySlug[slug] = child;
        }

        var templatesBySlug = new Dictionary<string, SignatureTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in catalog.Sources)
        {
            var template = new SignatureTemplate
            {
                OrganizationId = root.Id,
                Slug = source.Id.ToLowerInvariant(),
                Name = source.Id,
                Description = "Uvoženo iz mape s predlogami ob prvem zagonu.",
                Status = TemplateStatus.Live,
                NewHtml = source.NewHtml,
                NewText = source.NewText,
                ReplyHtml = source.ReplyHtml,
                ReplyText = source.ReplyText,
                PublishedVersion = 1,
                HasUnpublishedChanges = false,
                UpdatedBy = SystemActor,
            };
            db.Templates.Add(template);
            db.TemplateVersions.Add(new TemplateVersion
            {
                TemplateId = template.Id,
                Version = 1,
                NewHtml = source.NewHtml,
                NewText = source.NewText,
                ReplyHtml = source.ReplyHtml,
                ReplyText = source.ReplyText,
                Comment = "Začetni uvoz",
                PublishedBy = SystemActor,
            });
            templatesBySlug[source.Id] = template;
        }

        var priority = 0;
        foreach (var rule in settings.Rules)
        {
            priority += 10;
            var organization = !string.IsNullOrWhiteSpace(rule.OrganizationId)
                ? organizationsBySlug[rule.OrganizationId.Trim()]
                : root;
            db.Rules.Add(new AssignmentRule
            {
                OrganizationId = organization.Id,
                TemplateId = templatesBySlug[rule.TemplateId].Id,
                Priority = priority,
                Department = rule.Department,
                CompanyName = rule.CompanyName,
                UpnSuffix = rule.UpnSuffix,
                StartsUtc = rule.StartsUtc?.UtcDateTime,
                EndsUtc = rule.EndsUtc?.UtcDateTime,
                Description = "Uvoženo iz konfiguracije",
            });
        }

        // Brez pravil nihče ne bi dobil podpisa: privzeta predloga za vse.
        if (settings.Rules.Count == 0 && templatesBySlug.TryGetValue(settings.DefaultTemplate, out var fallback))
        {
            db.Rules.Add(new AssignmentRule
            {
                OrganizationId = root.Id,
                TemplateId = fallback.Id,
                Priority = 1000,
                Description = "Privzeti podpis za vse",
            });
        }

        db.AddAudit(SystemActor, "seed", "System", null, root.Id,
            $"Začetno polnjenje: {organizationsBySlug.Count} organizacij, {templatesBySlug.Count} podpisov, {settings.Rules.Count} pravil.");
        await db.SaveChangesAsync(cancellationToken);
        LogSeeded(organizationsBySlug.Count, templatesBySlug.Count);
    }

    private async Task EnsureOwnersAsync(CancellationToken cancellationToken)
    {
        var owners = options.Value.Portal.Owners
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => o.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();
        if (owners.Count == 0)
        {
            return;
        }

        var existing = await db.RoleAssignments
            .Where(a => a.ScopeType == ScopeType.Global && a.Role == PortalRole.Owner && owners.Contains(a.Principal))
            .Select(a => a.Principal)
            .ToListAsync(cancellationToken);

        foreach (var owner in owners.Except(existing))
        {
            db.RoleAssignments.Add(new RoleAssignment
            {
                Principal = owner,
                Role = PortalRole.Owner,
                ScopeType = ScopeType.Global,
                CreatedBy = SystemActor,
            });
            db.AddAudit(SystemActor, "access.grant", "RoleAssignment", null, null, $"{owner}: Owner (Global) iz SignetMail:Portal:Owners");
            LogOwnerAdded(owner);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Baza napolnjena iz konfiguracije: {Organizations} organizacij, {Templates} podpisov")]
    private partial void LogSeeded(int organizations, int templates);

    [LoggerMessage(Level = LogLevel.Information, Message = "Dodan lastnik portala {Owner}")]
    private partial void LogOwnerAdded(string owner);
}
