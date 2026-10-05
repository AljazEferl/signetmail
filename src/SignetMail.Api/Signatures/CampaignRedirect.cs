using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;
using SignetMail.Api.Tenancy;
using SignetMail.Core.Campaigns;

namespace SignetMail.Api.Signatures;

/// <summary>
/// Javna povezava pasice: GET /c/&lt;id&gt; prešteje klik in preusmeri na ciljni naslov z UTM oznakami.
/// Ciljni naslov je shranjen pri kampanji (ne v zahtevi), zato to ni odprta preusmeritev.
/// </summary>
public static class CampaignRedirect
{
    public static void MapCampaignRedirect(this WebApplication app)
    {
        app.MapMethods("/c/{id:guid}", ["GET", "HEAD"], async (Guid id, HttpContext http, SignatureConfigCache cache, CampaignStatsRecorder stats, SignetMailDbContext db, TenantContext tenants, CancellationToken ct) =>
        {
            // Povezava je javna in brez prijave: najemnik je tisti, ki mu kampanja pripada (povezave v starih mailih morajo delovati).
            var tenantId = await db.Campaigns.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.Id == id).Select(c => (Guid?)c.TenantId).FirstOrDefaultAsync(ct);
            if (tenantId is null)
            {
                return Results.NotFound();
            }

            using var tenantScope = tenants.Use(tenantId.Value);
            var snapshot = await cache.GetAsync(ct);
            if (!snapshot.CampaignTargets.TryGetValue(id, out var target))
            {
                return Results.NotFound();
            }

            // Brez piškotkov, brez Referer-ja; User-Agent se samo prebere za ločevanje robotov in se ne shrani.
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (!ClickFilter.IsAutomated(http.Request.Method, http.Request.Headers.UserAgent.ToString()))
            {
                stats.RecordClick(id);
            }

            return Results.Redirect(CampaignLinks.WithUtm(target.TargetUrl, target.UtmCampaign), permanent: false);
        }).AllowAnonymous();
    }
}
