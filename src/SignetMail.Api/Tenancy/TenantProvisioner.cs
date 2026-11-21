using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;

namespace SignetMail.Api.Tenancy;

/// <summary>Ustvari novega najemnika (stranko) z začetnimi podatki: korenska organizacija, predloge, privzeto pravilo in prvi lastnik.</summary>
public sealed class TenantProvisioner(IServiceScopeFactory scopes, TenantContext tenants, TenantStore store, TemplateCatalog catalog, IOptions<SignetMailOptions> options)
{
    public const string Actor = "onboarding";

    /// <summary>Vrne obstoječega najemnika z istim Entra ID ali ustvari novega. <paramref name="created"/> pove, kaj se je zgodilo.</summary>
    public async Task<(TenantInfo Tenant, bool Created)> EnsureAsync(string entraTenantId, string companyName, string ownerUpn, string termsVersion, CancellationToken cancellationToken)
    {
        var existing = await store.FindByEntraAsync(entraTenantId, cancellationToken);
        if (existing is not null)
        {
            return (existing, false);
        }

        companyName = string.IsNullOrWhiteSpace(companyName) ? ownerUpn[(ownerUpn.IndexOf('@') + 1)..] : companyName.Trim();
        var tenant = new Tenant
        {
            Name = companyName.Length > 200 ? companyName[..200] : companyName,
            EntraTenantId = entraTenantId.ToLowerInvariant(),
            PrimaryDomain = ownerUpn[(ownerUpn.IndexOf('@') + 1)..].ToLowerInvariant(),
            Status = options.Value.Platform.AutoApprove ? TenantStatus.Active : TenantStatus.Pending,
        };

        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync(cancellationToken);
        }

        using (tenants.Use(tenant.Id))
        {
            await using var scope = scopes.CreateAsyncScope();
            await SeedAsync(scope.ServiceProvider.GetRequiredService<SignetMailDbContext>(), tenant, ownerUpn.Trim().ToLowerInvariant(), termsVersion, cancellationToken);
        }

        await store.ReloadAsync(cancellationToken);
        return (store.Get(tenant.Id)!, true);
    }

    private async Task SeedAsync(SignetMailDbContext db, Tenant tenant, string ownerUpn, string termsVersion, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var root = new Organization { Slug = settings.Portal.RootOrganizationSlug, Name = tenant.Name };
        root.SetFields(new Dictionary<string, string> { ["name"] = tenant.Name });
        db.Organizations.Add(root);

        SignatureTemplate? fallback = null;
        foreach (var source in catalog.Sources)
        {
            var template = new SignatureTemplate
            {
                OrganizationId = root.Id,
                Slug = source.Id.ToLowerInvariant(),
                Name = source.Id,
                Description = "Začetna predloga.",
                Status = TemplateStatus.Live,
                NewHtml = source.NewHtml,
                NewText = source.NewText,
                ReplyHtml = source.ReplyHtml,
                ReplyText = source.ReplyText,
                PublishedVersion = 1,
                HasUnpublishedChanges = false,
                UpdatedBy = Actor,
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
                Comment = "Začetna predloga",
                PublishedBy = Actor,
            });
            if (string.Equals(source.Id, settings.DefaultTemplate, StringComparison.OrdinalIgnoreCase) || fallback is null)
            {
                fallback = template;
            }
        }

        if (fallback is not null)
        {
            // Izklopljeno: nova organizacija pride v okolje, kjer ljudje podpise že imajo.
            db.Rules.Add(new AssignmentRule
            {
                OrganizationId = root.Id,
                TemplateId = fallback.Id,
                Priority = 1000,
                Enabled = false,
                Description = "Privzeti podpis za vse (izklopljeno — vklopite, ko ste pripravljeni)",
            });
        }

        db.RoleAssignments.Add(new RoleAssignment
        {
            Principal = ownerUpn,
            Role = PortalRole.Owner,
            ScopeType = ScopeType.Global,
            CreatedBy = Actor,
        });
        db.AddAudit(ownerUpn, "tenant.terms", "Tenant", tenant.Id, root.Id, $"Sprejeti pogoji uporabe in pogodba o obdelavi podatkov (različica {termsVersion}).");
        db.AddAudit(Actor, "tenant.create", "Tenant", tenant.Id, root.Id, $"Organizacija {tenant.Name} vpisana; prvi lastnik {ownerUpn}.");
        await db.SaveChangesAsync(cancellationToken);
    }
}
