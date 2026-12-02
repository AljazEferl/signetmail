using System.Globalization;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Telemetry;

/// <summary>
/// Izbirna anonimna statistika (opt-in). Pošlje se samo naključen ID namestitve, različica in razpon števila aktivnih uporabnikov —
/// nobenih imen, e-naslovov ali domen. Brez izrecne privolitve lastnika se ne pošlje nič.
/// </summary>
public static class TelemetryStore
{
    public const string ConsentKey = "telemetry.consent";
    public const string InstallIdKey = "telemetry.installId";
    public const string LastSentKey = "telemetry.lastSentUtc";
    public const string PingPrefix = "telemetry.ping.";

    public static readonly string[] Buckets = ["1-10", "11-50", "51-100", "101-250", "251+"];

    public static string BucketFor(int activeUsers) => activeUsers switch
    {
        <= 10 => "1-10",
        <= 50 => "11-50",
        <= 100 => "51-100",
        <= 250 => "101-250",
        _ => "251+",
    };

    /// <summary>true, če se lastnik o anonimni statistiki še ni odločil (spremembe so do odločitve zaklenjene).</summary>
    public static async Task<bool> AcceptanceMissingAsync(SignetMailDbContext db, TelemetryOptions options, CancellationToken ct) =>
        options.Enabled && options.RequireAcceptance && await GetAsync(db, ConsentKey, ct) != "granted";

    public static async Task<string?> GetAsync(SignetMailDbContext db, string key, CancellationToken ct) =>
        (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct))?.Value;

    public static async Task SetAsync(SignetMailDbContext db, string key, string value, CancellationToken ct)
    {
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null)
        {
            db.Settings.Add(new AppSetting { Key = key, Value = value });
        }
        else
        {
            row.Value = value;
        }

        await db.SaveChangesAsync(ct);
    }
}

public sealed record TelemetryPing(string? InstallId, string? Version, string? Bucket);

public sealed record TelemetryConsentInput(bool Granted);

public static class TelemetryEndpoints
{
    /// <summary>Sprejem statistike (samo na strežniku ponudnika, če je SignetMail:Telemetry:AcceptPings=true).</summary>
    public static void MapTelemetryIngest(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/telemetry/ping", async (TelemetryPing ping, IOptions<SignetMailOptions> options, SignetMailDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            if (!options.Value.Telemetry.AcceptPings)
            {
                return Results.NotFound();
            }

            if (!Guid.TryParseExact(ping.InstallId, "N", out var id)
                || string.IsNullOrWhiteSpace(ping.Version) || ping.Version.Length > 32
                || ping.Bucket is null || !TelemetryStore.Buckets.Contains(ping.Bucket))
            {
                return Results.BadRequest();
            }

            var now = time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
            var key = TelemetryStore.PingPrefix + id.ToString("N");
            var existing = await TelemetryStore.GetAsync(db, key, ct);
            var first = existing?.Split('|') is { Length: 4 } parts ? parts[2] : now;
            await TelemetryStore.SetAsync(db, key, $"{ping.Version}|{ping.Bucket}|{first}|{now}", ct);
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting("telemetry");
    }
}

/// <summary>Pošilja statistiko enkrat dnevno, samo če je lastnik privolil.</summary>
public sealed partial class TelemetryService(
    IServiceScopeFactory scopes, IHttpClientFactory httpFactory, IOptions<SignetMailOptions> options, LicenseService license,
    TenantContext tenants, TimeProvider time, ILogger<TelemetryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
            do
            {
                await SendIfDueAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal async Task SendIfDueAsync(CancellationToken ct)
    {
        var settings = options.Value.Telemetry;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            if (await TelemetryStore.GetAsync(db, TelemetryStore.ConsentKey, ct) != "granted")
            {
                return;
            }

            var last = await TelemetryStore.GetAsync(db, TelemetryStore.LastSentKey, ct);
            if (DateTimeOffset.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var sent) && time.GetUtcNow() - sent < TimeSpan.FromHours(23))
            {
                return;
            }

            var installId = await TelemetryStore.GetAsync(db, TelemetryStore.InstallIdKey, ct);
            if (installId is null)
            {
                installId = Guid.NewGuid().ToString("N");
                await TelemetryStore.SetAsync(db, TelemetryStore.InstallIdKey, installId, ct);
            }

            var status = await license.GetStatusForAsync(tenants.DefaultId, ct);
            var version = typeof(TelemetryService).Assembly.GetName().Version?.ToString(3) ?? "0";
            var client = httpFactory.CreateClient("telemetry");
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client.PostAsJsonAsync(settings.Endpoint, new TelemetryPing(installId, version, TelemetryStore.BucketFor(status.ActiveUsers)), ct);
            if (response.IsSuccessStatusCode)
            {
                await TelemetryStore.SetAsync(db, TelemetryStore.LastSentKey, time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pošiljanje statistike ni uspelo ({Reason}); poskus se ponovi")]
    private partial void LogFailed(string reason);
}
