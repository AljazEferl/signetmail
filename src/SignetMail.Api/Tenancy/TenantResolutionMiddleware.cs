using System.Security.Claims;

namespace SignetMail.Api.Tenancy;

/// <summary>
/// Večnajemniški način: po prijavi določi najemnika iz zahtevka "tid" (Entra imenik, iz katerega prihaja uporabnik).
/// Neregistriran najemnik lahko kliče samo /api/onboarding (vpis); ustavljen najemnik ne more nič.
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next, TenantContext tenants, TenantStore store)
{
    private const string TenantIdClaim = "http://schemas.microsoft.com/identity/claims/tenantid";

    public static string? EntraTenantOf(ClaimsPrincipal user) => user.FindFirstValue("tid") ?? user.FindFirstValue(TenantIdClaim);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!tenants.MultiTenant || context.User.Identity?.IsAuthenticated != true || EntraTenantOf(context.User) is not { Length: > 0 } tid)
        {
            await next(context);
            return;
        }

        var info = await store.FindByEntraAsync(tid, context.RequestAborted);
        if (info is null)
        {
            if (context.Request.Path.StartsWithSegments("/api/onboarding"))
            {
                await next(context);
                return;
            }

            await Forbid(context, "tenant_not_registered", "Organizacija še ni vpisana v SignetMail.");
            return;
        }

        if (info.Status != Data.TenantStatus.Active)
        {
            // Stanje (čaka na potrditev / ustavljeno) mora ostati vidno v portalu.
            if (context.Request.Path.StartsWithSegments("/api/onboarding"))
            {
                await next(context);
                return;
            }

            await Forbid(context, info.Status == Data.TenantStatus.Pending ? "tenant_pending" : "tenant_suspended",
                info.Status == Data.TenantStatus.Pending ? "Organizacija čaka na potrditev ponudnika." : "Dostop za to organizacijo je začasno onemogočen.");
            return;
        }

        using var scope = tenants.Use(info.Id);
        await next(context);
    }

    private static Task Forbid(HttpContext context, string code, string message)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new { error = code, message });
    }
}
