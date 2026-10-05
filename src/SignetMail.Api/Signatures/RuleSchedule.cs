using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Signatures;

/// <summary>Stanje pravila glede na čas: Active, Scheduled (še ne velja), Expired (iztekla akcija) ali Disabled (ročno izklopljeno).</summary>
public static class RuleSchedule
{
    public const string Active = "Active";
    public const string Scheduled = "Scheduled";
    public const string Expired = "Expired";
    public const string Disabled = "Disabled";

    /// <summary>Čas iz API-ja/baze vedno razumemo kot UTC (SQLite izgubi oznako pasu).</summary>
    public static DateTime? AsUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } v => v,
        { Kind: DateTimeKind.Local } v => v.ToUniversalTime(),
        { } v => DateTime.SpecifyKind(v, DateTimeKind.Utc),
    };

    public static DateTimeOffset? ToOffset(DateTime? value) => AsUtc(value) is { } utc ? new DateTimeOffset(utc) : null;

    public static string StateOf(AssignmentRule rule, DateTimeOffset now)
    {
        if (ToOffset(rule.EndsUtc) is { } end && end <= now) return Expired;
        if (!rule.Enabled) return Disabled;
        if (ToOffset(rule.StartsUtc) is { } start && start > now) return Scheduled;
        return Active;
    }

    /// <summary>Napaka v časovnem oknu ali null. Vključeno pravilo s koncem v preteklosti bi se takoj spet izklopilo.</summary>
    public static string? Validate(DateTime? startsUtc, DateTime? endsUtc, bool enabled, DateTimeOffset now)
    {
        var start = ToOffset(startsUtc);
        var end = ToOffset(endsUtc);
        if (start is { } s && end is { } e && e <= s)
        {
            return "Konec veljavnosti mora biti po začetku.";
        }

        if (enabled && end is { } past && past <= now)
        {
            return "Konec veljavnosti je že mimo; nastavite poznejši datum ali pravilo izklopite.";
        }

        return null;
    }
}

/// <summary>
/// Izklopi pravila, katerih akcija se je iztekla (<see cref="AssignmentRule.EndsUtc"/>), in to zapiše v revizijsko sled.
/// Brez tega bi pravilo že ob izteku nehalo veljati (čas se preverja ob vsaki zahtevi), a ostalo bi videti vklopljeno.
/// </summary>
public sealed partial class RuleExpiry(SignetMailDbContext db, SignatureConfigCache cache, ILogger<RuleExpiry> logger)
{
    public async Task<int> ExpireAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var nowUtc = now.UtcDateTime;
        var expired = await db.Rules
            .Where(r => r.Enabled && r.EndsUtc != null && r.EndsUtc <= nowUtc)
            .ToListAsync(cancellationToken);
        if (expired.Count == 0)
        {
            return 0;
        }

        var templateNames = await db.Templates.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
        foreach (var rule in expired)
        {
            rule.Enabled = false;
            var name = templateNames.GetValueOrDefault(rule.TemplateId, "?");
            db.AddAudit(DatabaseInitializer.SystemActor, "rule.expire", "Rule", rule.Id, rule.OrganizationId,
                $"Promotion ended: the rule for signature {name} was switched off, remaining rules apply");
            LogExpired(rule.Id, name);
        }

        await db.SaveChangesAsync(cancellationToken);
        cache.Invalidate();
        return expired.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pravilo {RuleId} (podpis {Template}) je poteklo in je izklopljeno")]
    private partial void LogExpired(Guid ruleId, string template);
}

/// <summary>Vsako minuto izklopi potekla pravila. Napaka (npr. baza trenutno ni dosegljiva) ne ustavi storitve.</summary>
public sealed partial class RuleExpiryService(IServiceScopeFactory scopes, TenantStore tenantStore, TenantContext tenants, TimeProvider time, ILogger<RuleExpiryService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                foreach (var tenantId in await tenantStore.ActiveIdsAsync(stoppingToken))
                {
                    using var tenantScope = tenants.Use(tenantId);
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<RuleExpiry>().ExpireAsync(time.GetUtcNow(), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailed(ex);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Preverjanje potekel pravil ni uspelo")]
    private partial void LogFailed(Exception exception);
}
