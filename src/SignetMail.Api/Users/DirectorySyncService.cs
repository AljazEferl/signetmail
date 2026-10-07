namespace SignetMail.Api.Users;

/// <summary>
/// Ob zagonu in nato periodično prenese vse uporabnike v <see cref="UserDirectory"/>.
/// Ob napaki ostane zadnji uspešni posnetek — podpisi delujejo naprej s starimi podatki.
/// </summary>
public sealed partial class DirectorySyncService(
    IUserSource source,
    UserDirectory directory,
    GroupMembershipService groups,
    SignetMail.Api.Tenancy.TenantContext tenants,
    SignetMail.Api.Tenancy.TenantStore tenantStore,
    Microsoft.Extensions.Options.IOptions<SignetMailOptions> options,
    TimeProvider time,
    ILogger<DirectorySyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.Directory.SyncIntervalMinutes));
        using var timer = new PeriodicTimer(interval, time);

        do
        {
            foreach (var tenantId in SyncTargets())
            {
                await SyncTenantAsync(tenantId, stoppingToken);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Kateri najemniki se sinhronizirajo. Vir iz konfiguracije (Sample, Google) pripada samo privzetemu najemniku;
    /// samo Entra ID (Graph) bere imenik vsakega najemnika posebej, in to šele po administratorskem soglasju.
    /// </summary>
    private IEnumerable<Guid> SyncTargets()
    {
        if (!tenants.MultiTenant || options.Value.Directory.Source != "Graph")
        {
            return [tenants.DefaultId];
        }

        return tenantStore.All
            .Where(t => t.Status == SignetMail.Api.Data.TenantStatus.Active && (t.ConsentedUtc is not null || t.Id == tenants.DefaultId))
            .Select(t => t.Id)
            .ToList();
    }

    /// <summary>Takoj sinhronizira imenik enega najemnika (npr. ko stranka da soglasje).</summary>
    public async Task SyncTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var tenantScope = tenants.Use(tenantId);
        try
        {
            var users = await source.LoadAllAsync(cancellationToken);
            directory.Replace(users, time.GetUtcNow());
            LogSynced(users.Count);
            // Skupine in članstvo se osvežijo po uporabnikih; njihova napaka ne podre sinhronizacije uporabnikov.
            await groups.RefreshAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Zaustavitev aplikacije.
        }
        catch (Exception ex)
        {
            directory.ReportError(ex.Message);
            LogSyncFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Imenik sinhroniziran: {Count} uporabnikov")]
    private partial void LogSynced(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sinhronizacija imenika ni uspela")]
    private partial void LogSyncFailed(Exception exception);
}
