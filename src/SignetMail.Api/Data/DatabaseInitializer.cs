using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Signatures;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Data;

/// <summary>
/// Ob zagonu: ustvari shemo, ob prvem zagonu napolni bazo iz obstoječe konfiguracije
/// (predloge iz mape, Organization/Organizations, Rules) in zagotovi lastnike iz SignetMail:Portal:Owners.
/// </summary>
public sealed partial class DatabaseInitializer(
    SignetMailDbContext db,
    IOptions<SignetMailOptions> options,
    IServiceProvider services,
    TenantContext tenants,
    ILogger<DatabaseInitializer> logger)
{
    public const string SystemActor = "system";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await AddMissingColumnsAsync(cancellationToken);
        await AddMissingTablesAsync(cancellationToken);
        await AddAudienceColumnsAsync(cancellationToken);
        await AddPilotRequestColumnsAsync(cancellationToken);
        var defaultTenant = await EnsureTenantsAsync(cancellationToken);
        tenants.SetDefault(defaultTenant);

        // Vse nadaljnje (polnjenje, lastniki) velja za privzetega najemnika.
        using var tenantScope = tenants.Use(defaultTenant);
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

    /// <summary>Tabele kampanj za baze, ustvarjene pred njihovim obstojem (EnsureCreated obstoječe baze ne dopolni).</summary>
    private async Task AddMissingTablesAsync(CancellationToken cancellationToken)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        string[] statements = postgres
            ?
            [
                """
                CREATE TABLE IF NOT EXISTS "Campaigns" (
                  "Id" uuid NOT NULL PRIMARY KEY, "OrganizationId" uuid NOT NULL, "Name" character varying(200) NOT NULL,
                  "BannerUrl" text NOT NULL, "TargetUrl" text NOT NULL, "AltText" character varying(200) NOT NULL,
                  "UtmCampaign" character varying(64) NOT NULL, "IncludeInReplies" boolean NOT NULL, "Priority" integer NOT NULL,
                  "Enabled" boolean NOT NULL, "Department" text NULL, "CompanyName" text NULL, "UpnSuffix" text NULL,
                  "StartsUtc" timestamp with time zone NULL, "EndsUtc" timestamp with time zone NULL,
                  "CreatedUtc" timestamp with time zone NOT NULL, "CreatedBy" text NOT NULL,
                  "ApprovedBy" text NULL, "ApprovedUtc" timestamp with time zone NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_Campaigns_OrganizationId" ON "Campaigns" ("OrganizationId")""",
                """
                CREATE TABLE IF NOT EXISTS "CampaignStats" (
                  "CampaignId" uuid NOT NULL, "Day" date NOT NULL, "Served" bigint NOT NULL, "Clicks" bigint NOT NULL,
                  PRIMARY KEY ("CampaignId", "Day"))
                """,
                """CREATE TABLE IF NOT EXISTS "Settings" ("Key" character varying(100) NOT NULL PRIMARY KEY, "Value" text NOT NULL)""",
                """
                CREATE TABLE IF NOT EXISTS "LicenseUsage" (
                  "UserHash" character varying(64) NOT NULL PRIMARY KEY, "LastSeenDay" date NOT NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_LicenseUsage_LastSeenDay" ON "LicenseUsage" ("LastSeenDay")""",
                """
                CREATE TABLE IF NOT EXISTS "ApiTokens" (
                  "Id" uuid NOT NULL PRIMARY KEY, "Name" character varying(100) NOT NULL, "TokenHash" character varying(64) NOT NULL,
                  "Prefix" character varying(16) NOT NULL, "CreatedBy" text NOT NULL, "CreatedUtc" timestamp with time zone NOT NULL,
                  "ExpiresUtc" timestamp with time zone NULL, "LastUsedUtc" timestamp with time zone NULL, "RevokedUtc" timestamp with time zone NULL,
                  "CanWrite" boolean NOT NULL DEFAULT false)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ApiTokens_TokenHash" ON "ApiTokens" ("TokenHash")""",
                """
                CREATE TABLE IF NOT EXISTS "Tenants" (
                  "Id" uuid NOT NULL PRIMARY KEY, "Name" character varying(200) NOT NULL, "EntraTenantId" character varying(64) NULL,
                  "PrimaryDomain" character varying(255) NULL, "Status" integer NOT NULL, "CreatedUtc" timestamp with time zone NOT NULL,
                  "ConsentedUtc" timestamp with time zone NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_Tenants_EntraTenantId" ON "Tenants" ("EntraTenantId")""",
                """
                CREATE TABLE IF NOT EXISTS "ClientActivity" (
                  "TenantId" uuid NOT NULL, "Upn" character varying(256) NOT NULL, "Channel" character varying(16) NOT NULL,
                  "LastSeenUtc" timestamp with time zone NOT NULL, "ClientVersion" character varying(64) NULL,
                  PRIMARY KEY ("TenantId", "Upn", "Channel"))
                """,
                """
                CREATE TABLE IF NOT EXISTS "Images" (
                  "Id" uuid NOT NULL PRIMARY KEY, "TenantId" uuid NOT NULL, "FileName" character varying(64) NOT NULL,
                  "OriginalName" character varying(200) NULL, "Kind" character varying(16) NOT NULL, "Size" bigint NOT NULL,
                  "UploadedUtc" timestamp with time zone NOT NULL, "UploadedBy" text NOT NULL)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Images_TenantId_FileName" ON "Images" ("TenantId", "FileName")""",
                """
                CREATE TABLE IF NOT EXISTS "PilotRequests" (
                  "Id" uuid NOT NULL PRIMARY KEY, "Slug" character varying(32) NOT NULL, "Host" character varying(255) NOT NULL,
                  "Company" character varying(200) NOT NULL, "Domain" character varying(255) NOT NULL,
                  "ContactName" character varying(200) NOT NULL, "ContactEmail" character varying(256) NOT NULL,
                  "TermsAcceptedUtc" timestamp with time zone NOT NULL, "TermsVersion" character varying(32) NOT NULL,
                  "Token" character varying(64) NOT NULL, "EntraTenantId" character varying(64) NULL,
                  "EntraClientId" character varying(64) NULL, "Platform" character varying(16) NOT NULL DEFAULT 'entra',
                  "GoogleAdminEmail" character varying(256) NULL, "GoogleClientId" character varying(128) NULL, "Status" integer NOT NULL,
                  "CreatedUtc" timestamp with time zone NOT NULL, "DecidedUtc" timestamp with time zone NULL, "Note" text NULL)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PilotRequests_Token" ON "PilotRequests" ("Token")""",
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PilotRequests_Slug" ON "PilotRequests" ("Slug")""",
                """
                CREATE TABLE IF NOT EXISTS "PersonalFields" (
                  "TenantId" uuid NOT NULL, "Upn" character varying(256) NOT NULL, "Key" character varying(32) NOT NULL,
                  "Value" character varying(200) NOT NULL, PRIMARY KEY ("TenantId", "Upn", "Key"))
                """,
            ]
            :
            [
                """
                CREATE TABLE IF NOT EXISTS "Campaigns" (
                  "Id" TEXT NOT NULL CONSTRAINT "PK_Campaigns" PRIMARY KEY, "OrganizationId" TEXT NOT NULL, "Name" TEXT NOT NULL,
                  "BannerUrl" TEXT NOT NULL, "TargetUrl" TEXT NOT NULL, "AltText" TEXT NOT NULL,
                  "UtmCampaign" TEXT NOT NULL, "IncludeInReplies" INTEGER NOT NULL, "Priority" INTEGER NOT NULL,
                  "Enabled" INTEGER NOT NULL, "Department" TEXT NULL, "CompanyName" TEXT NULL, "UpnSuffix" TEXT NULL,
                  "StartsUtc" TEXT NULL, "EndsUtc" TEXT NULL, "CreatedUtc" TEXT NOT NULL, "CreatedBy" TEXT NOT NULL,
                  "ApprovedBy" TEXT NULL, "ApprovedUtc" TEXT NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_Campaigns_OrganizationId" ON "Campaigns" ("OrganizationId")""",
                """
                CREATE TABLE IF NOT EXISTS "CampaignStats" (
                  "CampaignId" TEXT NOT NULL, "Day" TEXT NOT NULL, "Served" INTEGER NOT NULL, "Clicks" INTEGER NOT NULL,
                  CONSTRAINT "PK_CampaignStats" PRIMARY KEY ("CampaignId", "Day"))
                """,
                """CREATE TABLE IF NOT EXISTS "Settings" ("Key" TEXT NOT NULL CONSTRAINT "PK_Settings" PRIMARY KEY, "Value" TEXT NOT NULL)""",
                """
                CREATE TABLE IF NOT EXISTS "LicenseUsage" (
                  "UserHash" TEXT NOT NULL CONSTRAINT "PK_LicenseUsage" PRIMARY KEY, "LastSeenDay" TEXT NOT NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_LicenseUsage_LastSeenDay" ON "LicenseUsage" ("LastSeenDay")""",
                """
                CREATE TABLE IF NOT EXISTS "ApiTokens" (
                  "Id" TEXT NOT NULL CONSTRAINT "PK_ApiTokens" PRIMARY KEY, "Name" TEXT NOT NULL, "TokenHash" TEXT NOT NULL,
                  "Prefix" TEXT NOT NULL, "CreatedBy" TEXT NOT NULL, "CreatedUtc" TEXT NOT NULL,
                  "ExpiresUtc" TEXT NULL, "LastUsedUtc" TEXT NULL, "RevokedUtc" TEXT NULL,
                  "CanWrite" INTEGER NOT NULL DEFAULT 0)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ApiTokens_TokenHash" ON "ApiTokens" ("TokenHash")""",
                """
                CREATE TABLE IF NOT EXISTS "Tenants" (
                  "Id" TEXT NOT NULL CONSTRAINT "PK_Tenants" PRIMARY KEY, "Name" TEXT NOT NULL, "EntraTenantId" TEXT NULL,
                  "PrimaryDomain" TEXT NULL, "Status" INTEGER NOT NULL, "CreatedUtc" TEXT NOT NULL, "ConsentedUtc" TEXT NULL)
                """,
                """CREATE INDEX IF NOT EXISTS "IX_Tenants_EntraTenantId" ON "Tenants" ("EntraTenantId")""",
                """
                CREATE TABLE IF NOT EXISTS "ClientActivity" (
                  "TenantId" TEXT NOT NULL, "Upn" TEXT NOT NULL, "Channel" TEXT NOT NULL, "LastSeenUtc" TEXT NOT NULL,
                  "ClientVersion" TEXT NULL, CONSTRAINT "PK_ClientActivity" PRIMARY KEY ("TenantId", "Upn", "Channel"))
                """,
                """
                CREATE TABLE IF NOT EXISTS "Images" (
                  "Id" TEXT NOT NULL CONSTRAINT "PK_Images" PRIMARY KEY, "TenantId" TEXT NOT NULL, "FileName" TEXT NOT NULL,
                  "OriginalName" TEXT NULL, "Kind" TEXT NOT NULL, "Size" INTEGER NOT NULL, "UploadedUtc" TEXT NOT NULL, "UploadedBy" TEXT NOT NULL)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Images_TenantId_FileName" ON "Images" ("TenantId", "FileName")""",
                """
                CREATE TABLE IF NOT EXISTS "PilotRequests" (
                  "Id" TEXT NOT NULL CONSTRAINT "PK_PilotRequests" PRIMARY KEY, "Slug" TEXT NOT NULL, "Host" TEXT NOT NULL,
                  "Company" TEXT NOT NULL, "Domain" TEXT NOT NULL, "ContactName" TEXT NOT NULL, "ContactEmail" TEXT NOT NULL,
                  "TermsAcceptedUtc" TEXT NOT NULL, "TermsVersion" TEXT NOT NULL, "Token" TEXT NOT NULL,
                  "EntraTenantId" TEXT NULL, "EntraClientId" TEXT NULL, "Platform" TEXT NOT NULL DEFAULT 'entra',
                  "GoogleAdminEmail" TEXT NULL, "GoogleClientId" TEXT NULL, "Status" INTEGER NOT NULL,
                  "CreatedUtc" TEXT NOT NULL, "DecidedUtc" TEXT NULL, "Note" TEXT NULL)
                """,
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PilotRequests_Token" ON "PilotRequests" ("Token")""",
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PilotRequests_Slug" ON "PilotRequests" ("Slug")""",
                """
                CREATE TABLE IF NOT EXISTS "PersonalFields" (
                  "TenantId" TEXT NOT NULL, "Upn" TEXT NOT NULL, "Key" TEXT NOT NULL, "Value" TEXT NOT NULL,
                  CONSTRAINT "PK_PersonalFields" PRIMARY KEY ("TenantId", "Upn", "Key"))
                """,
            ];

        foreach (var statement in statements)
        {
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }

        // Žetoni iz prve različice povezav (samo branje) nimajo stolpca CanWrite.
        if (postgres)
        {
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"ApiTokens\" ADD COLUMN IF NOT EXISTS \"CanWrite\" boolean NOT NULL DEFAULT false", cancellationToken);
        }
        else
        {
            var tokenColumns = await db.Database
                .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('ApiTokens')")
                .ToListAsync(cancellationToken);
            if (!tokenColumns.Contains("CanWrite", StringComparer.OrdinalIgnoreCase))
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ApiTokens\" ADD COLUMN \"CanWrite\" INTEGER NOT NULL DEFAULT 0", cancellationToken);
            }
        }

        // Tabela iz prejšnje različice (brez potrjevanja) dobi novi stolpec; obstoječe kampanje štejejo za potrjene.
        var columns = postgres
            ? await db.Database
                .SqlQueryRaw<string>("SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'Campaigns'")
                .ToListAsync(cancellationToken)
            : await db.Database
                .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Campaigns')")
                .ToListAsync(cancellationToken);
        if (columns.Contains("ApprovedBy", StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var dateType = postgres ? "timestamp with time zone" : "TEXT";
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Campaigns\" ADD COLUMN \"ApprovedBy\" " + (postgres ? "text" : "TEXT") + " NULL", cancellationToken);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Campaigns\" ADD COLUMN \"ApprovedUtc\" " + dateType + " NULL", cancellationToken);
        await db.Database.ExecuteSqlRawAsync("UPDATE \"Campaigns\" SET \"ApprovedBy\" = 'system', \"ApprovedUtc\" = \"CreatedUtc\"", cancellationToken);
    }

    private static readonly string[] TenantOwnedTables =
    [
        "Organizations", "Templates", "TemplateVersions", "Rules", "Campaigns", "CampaignStats",
        "RoleAssignments", "Audit", "LicenseUsage", "ApiTokens",
    ];

    /// <summary>
    /// Večnajemništvo: zagotovi privzetega najemnika in v obstoječe baze doda stolpec TenantId (vsi obstoječi podatki
    /// postanejo podatki privzetega najemnika), skupni indeksi (slug) postanejo unikatni znotraj najemnika,
    /// licenčne nastavitve pa dobijo predpono najemnika. Idempotentno.
    /// </summary>
    private async Task<Guid> EnsureTenantsAsync(CancellationToken cancellationToken)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var tenant = await db.Tenants.OrderBy(t => t.CreatedUtc).FirstOrDefaultAsync(cancellationToken);
        if (tenant is null)
        {
            var name = options.Value.Organization.GetValueOrDefault("name");
            tenant = new Tenant
            {
                Name = string.IsNullOrWhiteSpace(name) ? "Default" : name,
                EntraTenantId = string.IsNullOrWhiteSpace(options.Value.Graph.TenantId) ? null : options.Value.Graph.TenantId,
            };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync(cancellationToken);
        }

        // SQLite zapiše Guid kot veliki niz, Postgres kot uuid.
        var literal = postgres ? tenant.Id.ToString() : tenant.Id.ToString().ToUpperInvariant();
        foreach (var table in TenantOwnedTables)
        {
            var existing = postgres
                ? await db.Database
                    .SqlQueryRaw<string>($"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = '{table}'")
                    .ToListAsync(cancellationToken)
                : await db.Database
                    .SqlQueryRaw<string>($"SELECT name AS Value FROM pragma_table_info('{table}')")
                    .ToListAsync(cancellationToken);
            if (existing.Count > 0 && !existing.Contains("TenantId", StringComparer.OrdinalIgnoreCase))
            {
                await db.Database.ExecuteSqlRawAsync(
                    $"ALTER TABLE \"{table}\" ADD COLUMN \"TenantId\" {(postgres ? "uuid" : "TEXT")} NOT NULL DEFAULT '{literal}'", cancellationToken);
            }
        }

        // Slug je unikaten znotraj najemnika, ne več v celotni bazi.
        await db.Database.ExecuteSqlRawAsync("""DROP INDEX IF EXISTS "IX_Organizations_Slug" """, cancellationToken);
        await db.Database.ExecuteSqlRawAsync("""DROP INDEX IF EXISTS "IX_Templates_Slug" """, cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Organizations_TenantId_Slug" ON "Organizations" ("TenantId", "Slug")""", cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Templates_TenantId_Slug" ON "Templates" ("TenantId", "Slug")""", cancellationToken);

        // Licenčne nastavitve (ključ, začetek preizkusa, sol) so po najemniku: predpona "<tenant>:".
        await db.Database.ExecuteSqlRawAsync(
            $"UPDATE \"Settings\" SET \"Key\" = '{tenant.Id}:' || \"Key\" WHERE \"Key\" LIKE 'license.%'", cancellationToken);
        return tenant.Id;
    }

    /// <summary>
    /// Stolpci prijav na pilot, ki so prišli pozneje. Tabele nastajajo z CREATE TABLE IF NOT EXISTS,
    /// zato na bazi, ki tabelo že ima, nov stolpec ne nastane sam in zapis prijave odpove.
    /// </summary>
    private async Task AddPilotRequestColumnsAsync(CancellationToken cancellationToken)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var existing = postgres
            ? await db.Database
                .SqlQueryRaw<string>("SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'PilotRequests'")
                .ToListAsync(cancellationToken)
            : await db.Database
                .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('PilotRequests')")
                .ToListAsync(cancellationToken);

        if (existing.Count == 0) return;

        var text = postgres ? "text" : "TEXT";
        var columns = new (string Name, string Definition)[]
        {
            ("Platform", $"{text} NOT NULL DEFAULT 'entra'"),
            ("GoogleAdminEmail", $"{text} NULL"),
            ("GoogleClientId", $"{text} NULL"),
        };
        foreach (var (name, definition) in columns.Where(c => !existing.Contains(c.Name, StringComparer.OrdinalIgnoreCase)))
        {
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"PilotRequests\" ADD COLUMN \"{name}\" {definition}", cancellationToken);
        }
    }

    /// <summary>Stolpca za imenovane osebe in skupine v pravilih in kampanjah (obstoječe baze jih nimajo).</summary>
    private async Task AddAudienceColumnsAsync(CancellationToken cancellationToken)
    {
        var postgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        foreach (var table in new[] { "Rules", "Campaigns" })
        {
            var existing = postgres
                ? await db.Database
                    .SqlQueryRaw<string>($"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = '{table}'")
                    .ToListAsync(cancellationToken)
                : await db.Database
                    .SqlQueryRaw<string>($"SELECT name AS Value FROM pragma_table_info('{table}')")
                    .ToListAsync(cancellationToken);
            foreach (var column in new[] { "PeopleJson", "GroupsJson" }.Where(c => !existing.Contains(c, StringComparer.OrdinalIgnoreCase)))
            {
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {(postgres ? "text" : "TEXT")} NULL", cancellationToken);
            }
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
                Description = "Imported from the templates folder on first start.",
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
                Description = "Imported from configuration",
            });
        }

        // Privzeta predloga za vse, a IZKLOPLJENA. Nova namestitev nastane v tujem okolju, kjer ljudje
        // podpise že imajo; dokler skrbnik pravila ne vklopi, se ne sme zgoditi nič. Pravilo vseeno
        // ustvarimo, da ima pred sabo nekaj, kar samo pregleda in vklopi.
        if (settings.Rules.Count == 0 && templatesBySlug.TryGetValue(settings.DefaultTemplate, out var fallback))
        {
            db.Rules.Add(new AssignmentRule
            {
                OrganizationId = root.Id,
                TemplateId = fallback.Id,
                Priority = 1000,
                Enabled = false,
                Description = "Privzeti podpis za vse (izklopljeno — vklopite, ko ste pripravljeni)",
            });
        }

        db.AddAudit(SystemActor, "seed", "System", null, root.Id,
            $"Initial seed: {organizationsBySlug.Count} organizations, {templatesBySlug.Count} signatures, {settings.Rules.Count} rules.");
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
