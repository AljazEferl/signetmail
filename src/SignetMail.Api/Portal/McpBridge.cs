using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;
using SignetMail.Core.Rendering;
using Microsoft.EntityFrameworkCore;

namespace SignetMail.Api.Portal;

/// <summary>Rezultat klica portalnega endpointa prek MCP: HTTP stanje in telo (JSON).</summary>
public sealed record BridgeResult(int Status, string Body)
{
    public bool Ok => Status is >= 200 and < 300;

    /// <summary>Besedilo napake (polje "detail" iz ProblemDetails) ali kar telo.</summary>
    public string ErrorText()
    {
        try
        {
            using var document = JsonDocument.Parse(Body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("detail", out var detail))
            {
                return detail.GetString() ?? Body;
            }
        }
        catch (JsonException)
        {
        }

        return string.IsNullOrWhiteSpace(Body) ? $"HTTP {Status}" : Body;
    }

    public Guid? CreatedId()
    {
        try
        {
            using var document = JsonDocument.Parse(Body);
            return document.RootElement.TryGetProperty("id", out var id) && id.TryGetGuid(out var guid) ? guid : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Pisalna orodja MCP uporabljajo ISTO logiko kot portal (preverjanje predlog, HTML, kampanj, revizijska sled):
/// obstoječi endpoint se pokliče z izmišljenim dostopom omejene vloge. Objave in potrditve ni mogoče sprožiti,
/// ker za to ne obstaja nobeno orodje, vloga pa je Editor (pravila: samo ustvarjanje izklopljenega pravila).
/// </summary>
public static partial class PortalEndpoints
{
    public const string McpActorPrefix = "mcp:";

    /// <summary>Dostop za žeton: ena globalna vloga, ime v revizijski sledi je "mcp:&lt;ime žetona&gt;".</summary>
    internal static async Task<AccessContext> McpAccessAsync(SignetMailDbContext db, string tokenName, PortalRole role, CancellationToken ct)
    {
        var upn = $"{McpActorPrefix}{tokenName}".ToLowerInvariant();
        var user = new PortalUser(upn, null, tokenName);
        var organizations = await db.Organizations.AsNoTracking().ToListAsync(ct);
        var templates = await db.Templates.AsNoTracking().Select(t => new { t.Id, t.OrganizationId }).ToDictionaryAsync(t => t.Id, t => t.OrganizationId, ct);
        return AccessContext.Create(
            user,
            [new RoleAssignment { Principal = upn, Role = role, ScopeType = ScopeType.Global, CreatedBy = "mcp" }],
            organizations,
            templates);
    }

    internal static async Task<BridgeResult> RunAsync(IServiceProvider services, AccessContext access, Func<HttpContext, Task<IResult>> call)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Items[typeof(AccessContext)] = access;
        await using var body = new MemoryStream();
        context.Response.Body = body;
        var result = await call(context);
        await result.ExecuteAsync(context);
        return new BridgeResult(context.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private static T Svc<T>(HttpContext http) where T : notnull => http.RequestServices.GetRequiredService<T>();

    internal static Task<IResult> McpCreateTemplate(HttpContext http, Guid organizationId, TemplateCreateInput input) =>
        CreateTemplate(organizationId, input, http, Svc<SignetMailDbContext>(http), CancellationToken.None);

    internal static Task<IResult> McpUpdateTemplate(HttpContext http, Guid id, TemplateUpdateInput input) =>
        UpdateTemplate(id, input, http, Svc<SignetMailDbContext>(http), Svc<LiquidSignatureRenderer>(http), CancellationToken.None);

    internal static Task<IResult> McpSubmitTemplate(HttpContext http, Guid id) =>
        SubmitTemplate(id, http, Svc<SignetMailDbContext>(http), CancellationToken.None);

    internal static Task<IResult> McpPreviewTemplate(HttpContext http, Guid id, PreviewInput input) =>
        PreviewTemplate(id, input, http, Svc<SignetMailDbContext>(http), Svc<LiquidSignatureRenderer>(http), Svc<UserDirectory>(http), CancellationToken.None);

    internal static Task<IResult> McpCreateCampaign(HttpContext http, Guid organizationId, CampaignInput input) =>
        CreateCampaign(organizationId, input, http, Svc<SignetMailDbContext>(http), Svc<SignatureConfigCache>(http),
            Svc<GroupMembershipService>(http), Svc<TimeProvider>(http), CancellationToken.None);

    internal static Task<IResult> McpUpdateCampaign(HttpContext http, Guid id, CampaignInput input) =>
        UpdateCampaign(id, input, http, Svc<SignetMailDbContext>(http), Svc<SignatureConfigCache>(http),
            Svc<GroupMembershipService>(http), Svc<TimeProvider>(http), CancellationToken.None);

    internal static Task<IResult> McpCreateRule(HttpContext http, Guid organizationId, RuleInput input) =>
        CreateRule(organizationId, input, http, Svc<SignetMailDbContext>(http), Svc<SignatureConfigCache>(http),
            Svc<GroupMembershipService>(http), Svc<TimeProvider>(http), CancellationToken.None);
}
