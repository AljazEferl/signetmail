using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Zbira dnevne seštevke (vstavitve in kliki) v pomnilniku in jih občasno zapiše v bazo — endpoint za podpis
/// se kliče ob vsakem novem mailu, zato ne sme pisati v bazo ob vsaki zahtevi.
/// Shranjujejo se samo števila po kampanji in dnevu (UTC), nikoli IP, User-Agent ali podatki o prejemniku.
/// </summary>
public sealed partial class CampaignStatsRecorder(IServiceScopeFactory scopes, TimeProvider time, ILogger<CampaignStatsRecorder> logger)
{
    private readonly ConcurrentDictionary<(Guid Campaign, DateOnly Day), (long Served, long Clicks)> _pending = new();

    public void RecordServed(Guid campaignId) => Add(campaignId, 1, 0);

    public void RecordClick(Guid campaignId) => Add(campaignId, 0, 1);

    private void Add(Guid campaignId, long served, long clicks)
    {
        var day = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        _pending.AddOrUpdate(
            (campaignId, day),
            (served, clicks),
            (_, current) => (current.Served + served, current.Clicks + clicks));
    }

    /// <summary>Zapiše zbrano v bazo. Ob napaki se seštevki vrnejo v pomnilnik in poskus se ponovi ob naslednjem zagonu.</summary>
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        var batch = new List<((Guid Campaign, DateOnly Day) Key, (long Served, long Clicks) Value)>();
        foreach (var key in _pending.Keys.ToList())
        {
            if (_pending.TryRemove(key, out var value))
            {
                batch.Add((key, value));
            }
        }

        if (batch.Count == 0)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            // Kampanja določa najemnika; zbrano za izbrisane kampanje se zavrže.
            var ids = batch.Select(b => b.Key.Campaign).Distinct().ToList();
            var tenantOf = await db.Campaigns.IgnoreQueryFilters().AsNoTracking()
                .Where(c => ids.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.TenantId, cancellationToken);
            foreach (var ((campaign, day), (served, clicks)) in batch)
            {
                if (!tenantOf.TryGetValue(campaign, out var tenantId))
                {
                    continue;
                }

                var row = await db.CampaignStats.FindAsync([campaign, day], cancellationToken);
                if (row is null)
                {
                    db.CampaignStats.Add(new CampaignDayStat { CampaignId = campaign, Day = day, Served = served, Clicks = clicks, TenantId = tenantId });
                }
                else
                {
                    row.Served += served;
                    row.Clicks += clicks;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFlushFailed(ex);
            foreach (var (key, value) in batch)
            {
                _pending.AddOrUpdate(key, value, (_, current) => (current.Served + value.Served, current.Clicks + value.Clicks));
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Zapis statistike kampanj ni uspel; poskus se ponovi")]
    private partial void LogFlushFailed(Exception exception);
}

/// <summary>Vsakih nekaj sekund zapiše zbrano statistiko, ob zaustavitvi pa še zadnjo.</summary>
public sealed class CampaignStatsFlusher(CampaignStatsRecorder recorder) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await recorder.FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await recorder.FlushAsync(CancellationToken.None);
    }
}
