using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Core.Licensing;
using SignetMail.Core.Models;

namespace SignetMail.Api.Licensing;

/// <summary>Javni ključ izdajatelja licenc (ECDSA P-256, base64). Zasebni ključ ni nikjer v repozitoriju.</summary>
public static class LicenseKeys
{
    /// <summary>Vpiše lastnik produkta po ukazu <c>keygen</c> (orodje tools/SignetMail.LicenseTool). Prazno = licence se ne preverjajo.</summary>
    public const string IssuerPublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAER9kJUrxlvkX/3Fd2SH05oMrwnmsjjFuiavwWMJCbBoW+yuL/mnVVgMfF6VJFMxnzM06AZ2wyDwiQu/UH6S4zjA==";
}

/// <summary>
/// Ocenjuje licenco: ključ iz baze (ali nastavitev) + vgrajeni 30-dnevni preizkus + štetje aktivnih uporabnikov.
/// Rezultat se kratek čas predpomni, ker ga preverja vsak zapis v portalu.
/// </summary>
public sealed class LicenseService(IServiceScopeFactory scopes, IOptions<SignetMailOptions> options, TenantContext tenants, TimeProvider time)
{
    public const string KeySetting = "license.key";
    public const string TrialSetting = "license.trialStartedUtc";
    public const string SaltSetting = "license.salt";
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _lock = new(1, 1);

    // Licenca je po najemniku: vsaka stranka ima svoj ključ, preizkus in štetje uporabnikov.
    private readonly ConcurrentDictionary<Guid, (LicenseStatus Status, DateTimeOffset At)> _cached = new();

    /// <summary>Nastavitve licence so po najemniku: "&lt;tenant&gt;:license.key" itd.</summary>
    internal static string SettingKey(Guid tenantId, string name) => $"{tenantId}:{name}";

    private string PublicKey => string.IsNullOrWhiteSpace(options.Value.License.PublicKey) ? LicenseKeys.IssuerPublicKey : options.Value.License.PublicKey!;

    public void Invalidate() => _cached.TryRemove(tenants.CurrentId, out _);

    public void InvalidateAll() => _cached.Clear();

    public async ValueTask<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = tenants.CurrentId;
        if (_cached.TryGetValue(tenantId, out var fresh) && time.GetUtcNow() - fresh.At < CacheFor)
        {
            return fresh.Status;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_cached.TryGetValue(tenantId, out var again) && time.GetUtcNow() - again.At < CacheFor)
            {
                return again.Status;
            }

            var status = await ComputeAsync(tenantId, cancellationToken);
            _cached[tenantId] = (status, time.GetUtcNow());
            return status;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<LicenseStatus> ComputeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var now = time.GetUtcNow();

        var trialStart = await EnsureTrialStartAsync(db, tenantId, now, cancellationToken);
        var keyName = SettingKey(tenantId, KeySetting);
        var stored = (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == keyName, cancellationToken))?.Value;
        // Ključ iz nastavitev strežnika velja samo za privzetega najemnika (namestitev pri stranki).
        var key = !string.IsNullOrWhiteSpace(stored) ? stored : tenantId == tenants.DefaultId ? options.Value.License.Key : null;

        LicenseClaims? claims = null;
        if (!string.IsNullOrWhiteSpace(key) && LicenseCodec.TryVerify(key, PublicKey, out var parsed))
        {
            claims = parsed;
        }

        var cutoff = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-29);
        var active = await db.LicenseUsage.AsNoTracking().CountAsync(u => u.LastSeenDay >= cutoff, cancellationToken);
        return LicenseEvaluator.Evaluate(claims, trialStart, now, active, keyConfigured: !string.IsNullOrWhiteSpace(PublicKey), community: options.Value.License.Community);
    }

    /// <summary>Preizkus se začne ob prvem zagonu in se zapiše v bazo, da ga ni mogoče podaljšati z ponovnim zagonom.</summary>
    internal static async Task<DateTimeOffset> EnsureTrialStartAsync(SignetMailDbContext db, Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var name = SettingKey(tenantId, TrialSetting);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == name, cancellationToken);
        if (row is null)
        {
            row = new AppSetting { Key = name, Value = now.ToString("O") };
            db.Settings.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }

        return DateTimeOffset.TryParse(row.Value, out var started) ? started : now;
    }

    /// <summary>Stanje licence izbranega najemnika (za konzolo ponudnika).</summary>
    public async Task<LicenseStatus> GetStatusForAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        using var scope = tenants.Use(tenantId);
        return await GetStatusAsync(cancellationToken);
    }

    /// <summary>Licenčni ključ za izbranega najemnika (konzola ponudnika).</summary>
    public async Task<(LicenseClaims? Claims, string? Error)> ApplyKeyForAsync(Guid tenantId, string? key, CancellationToken cancellationToken = default)
    {
        using var scope = tenants.Use(tenantId);
        return await ApplyKeyAsync(key, cancellationToken);
    }

    /// <summary>Preizkus izbranega najemnika traja še <paramref name="days"/> dni od zdaj (izdani ključ ima prednost).</summary>
    public async Task ExtendTrialAsync(Guid tenantId, int days, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var name = SettingKey(tenantId, TrialSetting);
        var start = time.GetUtcNow().AddDays(days - LicenseEvaluator.TrialDays).ToString("O");
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == name, cancellationToken);
        if (row is null)
        {
            db.Settings.Add(new AppSetting { Key = name, Value = start });
        }
        else
        {
            row.Value = start;
        }

        await db.SaveChangesAsync(cancellationToken);
        _cached.TryRemove(tenantId, out _);
    }

    /// <summary>Preveri ključ in ga shrani. Vrne napako ali null.</summary>
    public async Task<(LicenseClaims? Claims, string? Error)> ApplyKeyAsync(string? key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(PublicKey))
        {
            return (null, "Na strežniku ni nastavljen javni ključ izdajatelja licenc, zato ključa ni mogoče preveriti.");
        }

        if (!LicenseCodec.TryVerify(key, PublicKey, out var claims))
        {
            return (null, "Licenčni ključ ni veljaven (napačen podpis ali poškodovan).");
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var keyName = SettingKey(tenants.CurrentId, KeySetting);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == keyName, cancellationToken);
        if (row is null)
        {
            db.Settings.Add(new AppSetting { Key = keyName, Value = key!.Trim() });
        }
        else
        {
            row.Value = key!.Trim();
        }

        await db.SaveChangesAsync(cancellationToken);
        Invalidate();
        return (claims, null);
    }

    /// <summary>Sol te namestitve za razpršek uporabnika (ustvari se ob prvi uporabi).</summary>
    internal static async Task<string> GetSaltAsync(SignetMailDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
        var name = SettingKey(tenantId, SaltSetting);
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == name, cancellationToken);
        if (row is null)
        {
            row = new AppSetting { Key = name, Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) };
            db.Settings.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }

        return row.Value;
    }
}

/// <summary>
/// Beleži, kateri uporabniki so prejeli podpis (samo razpršek in dan). Zbira v pomnilniku in zapisuje občasno,
/// ker se endpoint za podpis kliče ob vsakem novem mailu.
/// </summary>
public sealed partial class LicenseUsageRecorder(IServiceScopeFactory scopes, TimeProvider time, LicenseService license, TenantContext tenants, ILogger<LicenseUsageRecorder> logger)
{
    private readonly ConcurrentDictionary<(Guid Tenant, string Upn), DateOnly> _pending = new();

    public void Record(UserProfile user) =>
        _pending[(tenants.CurrentId, user.UserPrincipalName.Trim().ToLowerInvariant())] = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        var batch = new List<KeyValuePair<(Guid Tenant, string Upn), DateOnly>>();
        foreach (var key in _pending.Keys.ToList())
        {
            if (_pending.TryRemove(key, out var day))
            {
                batch.Add(new(key, day));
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
            foreach (var group in batch.GroupBy(b => b.Key.Tenant))
            {
                // Vsak najemnik ima svojo sol in svoje štetje.
                using var tenantScope = tenants.Use(group.Key);
                var salt = await LicenseService.GetSaltAsync(db, group.Key, cancellationToken);
                foreach (var entry in group)
                {
                    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(salt + entry.Key.Upn)));
                    var row = await db.LicenseUsage.FindAsync([hash], cancellationToken);
                    if (row is null)
                    {
                        db.LicenseUsage.Add(new LicenseUsageRow { UserHash = hash, LastSeenDay = entry.Value, TenantId = group.Key });
                    }
                    else if (entry.Value > row.LastSeenDay)
                    {
                        row.LastSeenDay = entry.Value;
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
                license.Invalidate();
            }

            // Zapisi starejši od 60 dni nimajo več pomena za štetje (okno je 30 dni), pri nobenem najemniku.
            var old = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-60);
            await db.LicenseUsage.IgnoreQueryFilters().Where(u => u.LastSeenDay < old).ExecuteDeleteAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFlushFailed(ex);
            foreach (var (key, day) in batch)
            {
                _pending.TryAdd(key, day);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Zapis uporabe za licenco ni uspel; poskus se ponovi")]
    private partial void LogFlushFailed(Exception exception);
}

public sealed class LicenseUsageFlusher(LicenseUsageRecorder recorder) : BackgroundService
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
