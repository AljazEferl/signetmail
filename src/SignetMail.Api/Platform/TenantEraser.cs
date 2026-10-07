using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Api.Signatures;
using SignetMail.Api.Tenancy;
using SignetMail.Api.Users;

namespace SignetMail.Api.Platform;

/// <summary>Trajno izbriše vse podatke stranke (pogodba o obdelavi: izbris po prenehanju) in jo odstrani iz pomnilnika.</summary>
public sealed class TenantEraser(IServiceScopeFactory scopes, TenantStore store, UserDirectory directory, SignatureConfigCache configCache, LicenseService license, ILogger<TenantEraser> logger)
{
    public async Task DeleteAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.CampaignStats.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.Rules.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.Campaigns.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.TemplateVersions.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.Templates.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.Organizations.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.RoleAssignments.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.Audit.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.LicenseUsage.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            await db.ApiTokens.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
            var prefix = $"{tenantId}:";
            await db.Settings.Where(x => x.Key.StartsWith(prefix)).ExecuteDeleteAsync(cancellationToken);
            await db.Tenants.Where(x => x.Id == tenantId).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        directory.Forget(tenantId);
        configCache.InvalidateAll();
        license.InvalidateAll();
        await store.ReloadAsync(cancellationToken);
        logger.LogWarning("Stranka {TenantId} je izbrisana", tenantId);
    }
}
