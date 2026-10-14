using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Data;
using SignetMail.Api.Telemetry;

namespace SignetMail.Api.Portal;

public sealed record TelemetryStatusDto(bool Available, string Consent);

public sealed record TelemetrySummaryDto(int Installations, int ActiveLast30Days, Dictionary<string, int> ByBucket);

public static partial class PortalEndpoints
{
    private static void MapTelemetry(RouteGroupBuilder portal)
    {
        portal.MapGet("/telemetry", async (HttpContext http, IOptions<SignetMailOptions> options, SignetMailDbContext db, CancellationToken ct) =>
        {
            var access = Access(http);
            if (!access.IsOwner)
            {
                return Forbidden();
            }

            var consent = await TelemetryStore.GetAsync(db, TelemetryStore.ConsentKey, ct);
            return Results.Ok(new TelemetryStatusDto(options.Value.Telemetry.Enabled, consent ?? "unset"));
        });

        portal.MapPut("/telemetry", async (TelemetryConsentInput input, HttpContext http, IOptions<SignetMailOptions> options, SignetMailDbContext db, CancellationToken ct) =>
        {
            if (!Access(http).IsOwner)
            {
                return Forbidden("Statistiko lahko nastavi samo lastnik.");
            }

            if (!options.Value.Telemetry.Enabled)
            {
                return Results.NotFound();
            }

            await TelemetryStore.SetAsync(db, TelemetryStore.ConsentKey, input.Granted ? "granted" : "declined", ct);
            return Results.NoContent();
        });

        // Povzetek prejetih statistik (samo na strežniku ponudnika, ki sprejema statistiko).
        portal.MapGet("/telemetry/summary", async (HttpContext http, IOptions<SignetMailOptions> options, SignetMailDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            if (!Access(http).IsOwner)
            {
                return Forbidden();
            }

            if (!options.Value.Telemetry.AcceptPings)
            {
                return Results.NotFound();
            }

            var cutoff = time.GetUtcNow().AddDays(-30);
            var rows = (await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith(TelemetryStore.PingPrefix)).Select(s => s.Value).ToListAsync(ct))
                .Select(v => v.Split('|')).Where(p => p.Length == 4).ToList();
            var recent = rows.Where(p => DateTimeOffset.TryParse(p[3], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var seen) && seen >= cutoff).ToList();
            var byBucket = TelemetryStore.Buckets.ToDictionary(b => b, b => recent.Count(p => p[1] == b));
            return Results.Ok(new TelemetrySummaryDto(rows.Count, recent.Count, byBucket));
        });
    }
}
