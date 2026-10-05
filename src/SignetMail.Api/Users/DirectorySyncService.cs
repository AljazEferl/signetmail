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
    Microsoft.Extensions.Options.IOptions<SignetMailOptions> options,
    TimeProvider time,
    ILogger<DirectorySyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Vir imenika, nastavljen v konfiguraciji, pripada privzetemu najemniku.
        using var tenantScope = tenants.Use(tenants.DefaultId);
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.Directory.SyncIntervalMinutes));
        using var timer = new PeriodicTimer(interval, time);

        do
        {
            await SyncOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SyncOnceAsync(CancellationToken cancellationToken)
    {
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
