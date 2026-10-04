using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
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
public sealed class LicenseService(IServiceScopeFactory scopes, IOptions<SignetMailOptions> options, TimeProvider time)
{
    public const string KeySetting = "license.key";
    public const string TrialSetting = "license.trialStartedUtc";
    public const string SaltSetting = "license.salt";
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private (LicenseStatus Status, DateTimeOffset At)? _cached;

    private string PublicKey => string.IsNullOrWhiteSpace(options.Value.License.PublicKey) ? LicenseKeys.IssuerPublicKey : options.Value.License.PublicKey!;

    public void Invalidate() => _cached = null;

    public async ValueTask<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is { } fresh && time.GetUtcNow() - fresh.At < CacheFor)
        {
            return fresh.Status;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_cached is { } again && time.GetUtcNow() - again.At < CacheFor)
            {
                return again.Status;
            }

            var status = await ComputeAsync(cancellationToken);
            _cached = (status, time.GetUtcNow());
            return status;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<LicenseStatus> ComputeAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var now = time.GetUtcNow();

        var trialStart = await EnsureTrialStartAsync(db, now, cancellationToken);
        var stored = (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == KeySetting, cancellationToken))?.Value;
        var key = string.IsNullOrWhiteSpace(stored) ? options.Value.License.Key : stored;

        LicenseClaims? claims = null;
        if (!string.IsNullOrWhiteSpace(key) && LicenseCodec.TryVerify(key, PublicKey, out var parsed))
        {
            claims = parsed;
        }

        var cutoff = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-29);
        var active = await db.LicenseUsage.AsNoTracking().CountAsync(u => u.LastSeenDay >= cutoff, cancellationToken);
        return LicenseEvaluator.Evaluate(claims, trialStart, now, active, keyConfigured: !string.IsNullOrWhiteSpace(PublicKey));
    }

    /// <summary>Preizkus se začne ob prvem zagonu in se zapiše v bazo, da ga ni mogoče podaljšati z ponovnim zagonom.</summary>
    internal static async Task<DateTimeOffset> EnsureTrialStartAsync(SignetMailDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == TrialSetting, cancellationToken);
        if (row is null)
        {
            row = new AppSetting { Key = TrialSetting, Value = now.ToString("O") };
            db.Settings.Add(row);
            await db.SaveChangesAsync(cancellationToken);
        }

        return DateTimeOffset.TryParse(row.Value, out var started) ? started : now;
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
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == KeySetting, cancellationToken);
        if (row is null)
        {
            db.Settings.Add(new AppSetting { Key = KeySetting, Value = key!.Trim() });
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
    internal static async Task<string> GetSaltAsync(SignetMailDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SaltSetting, cancellationToken);
        if (row is null)
        {
            row = new AppSetting { Key = SaltSetting, Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) };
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
public sealed partial class LicenseUsageRecorder(IServiceScopeFactory scopes, TimeProvider time, LicenseService license, ILogger<LicenseUsageRecorder> logger)
{
    private readonly ConcurrentDictionary<string, DateOnly> _pending = new(StringComparer.OrdinalIgnoreCase);

    public void Record(UserProfile user) =>
        _pending[user.UserPrincipalName.Trim().ToLowerInvariant()] = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        var batch = new List<KeyValuePair<string, DateOnly>>();
        foreach (var key in _pending.Keys.ToList())
        {
            if (_pending.TryRemove(key, out var day))
            {
                batch.Add(new(key, day));
            }
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            if (batch.Count > 0)
            {
                var salt = await LicenseService.GetSaltAsync(db, cancellationToken);
                foreach (var (upn, day) in batch)
                {
                    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(salt + upn)));
                    var row = await db.LicenseUsage.FindAsync([hash], cancellationToken);
                    if (row is null)
                    {
                        db.LicenseUsage.Add(new LicenseUsageRow { UserHash = hash, LastSeenDay = day });
                    }
                    else if (day > row.LastSeenDay)
                    {
                        row.LastSeenDay = day;
                    }
                }
            }

            // Zapisi starejši od 60 dni nimajo več pomena za štetje (okno je 30 dni).
            var old = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-60);
            await db.LicenseUsage.Where(u => u.LastSeenDay < old).ExecuteDeleteAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (batch.Count > 0)
            {
                license.Invalidate();
            }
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
