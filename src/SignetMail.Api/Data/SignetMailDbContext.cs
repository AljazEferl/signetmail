using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Data;

public sealed class SignetMailDbContext(DbContextOptions<SignetMailDbContext> options, TenantContext tenants) : DbContext(options)
{
    /// <summary>Najemnik, katerega podatke vidi ta kontekst (bere se ob vsaki poizvedbi, zato filtri vedno ustrezajo trenutni zahtevi).</summary>
    public Guid CurrentTenantId => tenants.CurrentId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<SignatureTemplate> Templates => Set<SignatureTemplate>();
    public DbSet<TemplateVersion> TemplateVersions => Set<TemplateVersion>();
    public DbSet<AssignmentRule> Rules => Set<AssignmentRule>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<CampaignDayStat> CampaignStats => Set<CampaignDayStat>();
    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<LicenseUsageRow> LicenseUsage => Set<LicenseUsageRow>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<ClientActivity> ClientActivity => Set<ClientActivity>();
    public DbSet<UploadedImage> Images => Set<UploadedImage>();
    public DbSet<PersonalFieldValue> PersonalFields => Set<PersonalFieldValue>();
    public DbSet<PilotRequest> PilotRequests => Set<PilotRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(e =>
        {
            e.HasIndex(t => t.EntraTenantId);
            e.Property(t => t.Name).HasMaxLength(200);
            e.Property(t => t.EntraTenantId).HasMaxLength(64);
            e.Property(t => t.PrimaryDomain).HasMaxLength(255);
        });

        modelBuilder.Entity<Organization>(e =>
        {
            e.HasIndex(o => new { o.TenantId, o.Slug }).IsUnique();
            e.HasIndex(o => o.ParentId);
            e.Property(o => o.Slug).HasMaxLength(64);
            e.Property(o => o.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<SignatureTemplate>(e =>
        {
            e.HasIndex(t => new { t.TenantId, t.Slug }).IsUnique();
            e.HasIndex(t => t.OrganizationId);
            e.Property(t => t.Slug).HasMaxLength(64);
            e.Property(t => t.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<TemplateVersion>(e => e.HasIndex(v => new { v.TemplateId, v.Version }).IsUnique());

        modelBuilder.Entity<AssignmentRule>(e =>
        {
            e.HasIndex(r => r.OrganizationId);
            e.HasIndex(r => r.Priority);
        });

        modelBuilder.Entity<Campaign>(e =>
        {
            e.HasIndex(c => c.OrganizationId);
            e.Property(c => c.Name).HasMaxLength(200);
            e.Property(c => c.AltText).HasMaxLength(200);
            e.Property(c => c.UtmCampaign).HasMaxLength(64);
        });

        modelBuilder.Entity<CampaignDayStat>(e => e.HasKey(s => new { s.CampaignId, s.Day }));

        modelBuilder.Entity<AppSetting>(e =>
        {
            e.ToTable("Settings");
            e.HasKey(a => a.Key);
            e.Property(a => a.Key).HasMaxLength(100);
        });

        modelBuilder.Entity<LicenseUsageRow>(e =>
        {
            e.ToTable("LicenseUsage");
            e.HasKey(u => u.UserHash);
            e.Property(u => u.UserHash).HasMaxLength(64);
            e.HasIndex(u => u.LastSeenDay);
        });

        modelBuilder.Entity<ClientActivity>(e =>
        {
            e.ToTable("ClientActivity");
            e.HasKey(a => new { a.TenantId, a.Upn, a.Channel });
            e.Property(a => a.Upn).HasMaxLength(256);
            e.Property(a => a.Channel).HasMaxLength(16);
            e.Property(a => a.ClientVersion).HasMaxLength(64);
        });

        modelBuilder.Entity<PersonalFieldValue>(e =>
        {
            e.ToTable("PersonalFields");
            e.HasKey(p => new { p.TenantId, p.Upn, p.Key });
            e.Property(p => p.Upn).HasMaxLength(256);
            e.Property(p => p.Key).HasMaxLength(32);
            e.Property(p => p.Value).HasMaxLength(200);
        });

        modelBuilder.Entity<UploadedImage>(e =>
        {
            e.ToTable("Images");
            e.Property(i => i.FileName).HasMaxLength(64);
            e.Property(i => i.OriginalName).HasMaxLength(200);
            e.Property(i => i.Kind).HasMaxLength(16);
            e.HasIndex(i => new { i.TenantId, i.FileName }).IsUnique();
        });

        modelBuilder.Entity<ApiToken>(e =>
        {
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.Property(t => t.Name).HasMaxLength(100);
            e.Property(t => t.TokenHash).HasMaxLength(64);
            e.Property(t => t.Prefix).HasMaxLength(16);
        });

        modelBuilder.Entity<RoleAssignment>(e =>
        {
            e.HasIndex(a => a.Principal);
            e.HasIndex(a => new { a.ScopeType, a.ScopeId });
            e.Property(a => a.Principal).HasMaxLength(320);
        });

        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.HasIndex(a => a.TimestampUtc);
            e.HasIndex(a => a.OrganizationId);
        });

        // Izolacija najemnikov: vsaka poizvedba vidi samo zapise trenutnega najemnika.
        modelBuilder.Entity<Organization>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SignatureTemplate>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<TemplateVersion>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<AssignmentRule>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<Campaign>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CampaignDayStat>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<RoleAssignment>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<AuditEntry>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<LicenseUsageRow>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ApiToken>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ClientActivity>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<UploadedImage>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PersonalFieldValue>().HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Novi zapisi dobijo trenutnega najemnika; spreminjanje ali brisanje zapisa drugega najemnika je napaka
    /// (druga plast zaščite poleg filtrov).
    /// </summary>
    private void StampTenant()
    {
        var current = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added when entry.Entity.TenantId == Guid.Empty:
                    entry.Entity.TenantId = current != Guid.Empty
                        ? current
                        : throw new InvalidOperationException("Zapisa ni mogoče shraniti brez najemnika (tenant).");
                    break;
                case EntityState.Modified or EntityState.Deleted when current != Guid.Empty && entry.Entity.TenantId != current:
                    throw new InvalidOperationException("Poskus spreminjanja podatkov drugega najemnika.");
            }
        }
    }

    public void AddAudit(string actor, string action, string entityType, Guid? entityId, Guid? organizationId, string summary) =>
        Audit.Add(new AuditEntry
        {
            Actor = actor,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OrganizationId = organizationId,
            Summary = summary.Length > 1000 ? summary[..1000] : summary,
        });
}
