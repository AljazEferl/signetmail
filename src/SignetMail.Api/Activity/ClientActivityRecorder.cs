using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Core.Models;

namespace SignetMail.Api.Activity;

/// <summary>
/// Beleži, kdaj je oseba nazadnje dobila podpis po kanalu (add-in, agent). Zapisi se zbirajo v pomnilniku in
/// v bazo pišejo v paketih (<see cref="ClientActivityFlusher"/>), da vstavljanje podpisa ne čaka na bazo.
/// </summary>
public sealed partial class ClientActivityRecorder(IServiceScopeFactory scopes, TimeProvider time, TenantContext tenants, ILogger<ClientActivityRecorder> logger)
{
    public const string AddinChannel = "addin";
    public const string AgentChannel = "agent";
    public const string ApiChannel = "api";

    /// <summary>Glava, s katero se add-in predstavi, npr. "addin/1.4.0".</summary>
    public const string ClientHeader = "X-SignetMail-Client";

    private readonly ConcurrentDictionary<(Guid Tenant, string Upn, string Channel), (DateTime Seen, string? Version)> _pending = new();

    [GeneratedRegex("^[0-9A-Za-z.+-]{1,32}$")]
    private static partial Regex VersionPattern();

    /// <summary>Kanal in različica iz zahtevka; neznane vrednosti štejejo kot "api".</summary>
    public static (string Channel, string? Version) Identify(HttpRequest request)
    {
        static string? Version(string value) => VersionPattern().IsMatch(value) ? value : null;

        var client = request.Headers[ClientHeader].ToString();
        if (client.StartsWith("addin/", StringComparison.OrdinalIgnoreCase) || client.Equals("addin", StringComparison.OrdinalIgnoreCase))
        {
            return (AddinChannel, client.Length > 6 ? Version(client[6..]) : null);
        }

        var agent = request.Headers.UserAgent.ToString();
        const string prefix = "SignetMail.Agent/";
        if (agent.StartsWith(prefix, StringComparison.Ordinal))
        {
            var rest = agent[prefix.Length..].Split(' ')[0];
            return (AgentChannel, Version(rest));
        }

        return (ApiChannel, null);
    }

    public void Record(UserProfile user, string channel, string? version) =>
        _pending[(tenants.CurrentId, user.UserPrincipalName.Trim().ToLowerInvariant(), channel)] = (time.GetUtcNow().UtcDateTime, version);

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        var batch = new List<KeyValuePair<(Guid Tenant, string Upn, string Channel), (DateTime Seen, string? Version)>>();
        foreach (var key in _pending.Keys.ToList())
        {
            if (_pending.TryRemove(key, out var value)) batch.Add(new(key, value));
        }

        if (batch.Count == 0) return;

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            foreach (var group in batch.GroupBy(b => b.Key.Tenant))
            {
                using var tenantScope = tenants.Use(group.Key);
                foreach (var (key, value) in group)
                {
                    var row = await db.ClientActivity.FindAsync([key.Tenant, key.Upn, key.Channel], cancellationToken);
                    if (row is null)
                    {
                        db.ClientActivity.Add(new ClientActivity
                        {
                            TenantId = key.Tenant, Upn = key.Upn, Channel = key.Channel, LastSeenUtc = value.Seen, ClientVersion = value.Version,
                        });
                    }
                    else if (value.Seen > row.LastSeenUtc)
                    {
                        row.LastSeenUtc = value.Seen;
                        row.ClientVersion = value.Version ?? row.ClientVersion;
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            // Zapisi starejši od pol leta nimajo več pomena (oseba je odšla ali kanal ni več v uporabi).
            var old = time.GetUtcNow().UtcDateTime.AddDays(-180);
            await db.ClientActivity.IgnoreQueryFilters().Where(a => a.LastSeenUtc < old).ExecuteDeleteAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFlushFailed(ex);
            foreach (var (key, value) in batch) _pending.TryAdd(key, value);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Zapis aktivnosti odjemalcev v bazo ni uspel; poskusim znova")]
    private partial void LogFlushFailed(Exception exception);
}

public sealed class ClientActivityFlusher(ClientActivityRecorder recorder) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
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
