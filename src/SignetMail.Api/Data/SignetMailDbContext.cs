using Microsoft.EntityFrameworkCore;

namespace SignetMail.Api.Data;

public sealed class SignetMailDbContext(DbContextOptions<SignetMailDbContext> options) : DbContext(options)
{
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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(e =>
        {
            e.HasIndex(o => o.Slug).IsUnique();
            e.HasIndex(o => o.ParentId);
            e.Property(o => o.Slug).HasMaxLength(64);
            e.Property(o => o.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<SignatureTemplate>(e =>
        {
            e.HasIndex(t => t.Slug).IsUnique();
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
