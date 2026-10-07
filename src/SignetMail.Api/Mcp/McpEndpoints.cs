using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using SignetMail.Api.Addin;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Mcp;

/// <summary>
/// /mcp — strežnik MCP za orodja z umetno inteligenco (Claude Code, Claude Desktop, claude.ai …).
/// Prijava z dostopnim žetonom iz portala (stran Povezave): glava <c>Authorization: Bearer smt_…</c>
/// ali, za odjemalce brez glav (claude.ai), naslov <c>/mcp/smt_…</c>.
/// </summary>
public static class McpEndpoints
{
    /// <summary>Največja velikost zahteve; sporočila MCP so majhna.</summary>
    public const int MaxBodyBytes = 256 * 1024;

    public static void MapMcp(this IEndpointRouteBuilder app)
    {
        app.MapPost("/mcp", (HttpContext http, ApiTokenService tokens, McpServer server, TenantContext tenants, TenantStore store, IOptions<SignetMailOptions> options) =>
            HandleAsync(http, null, tokens, server, tenants, store, options.Value)).AllowAnonymous().RequireRateLimiting("mcp");
        app.MapPost("/mcp/{token}", (string token, HttpContext http, ApiTokenService tokens, McpServer server, TenantContext tenants, TenantStore store, IOptions<SignetMailOptions> options) =>
            HandleAsync(http, token, tokens, server, tenants, store, options.Value)).AllowAnonymous().RequireRateLimiting("mcp");

        // Strežnik ne pošilja sporočil sam (brez SSE) in ne vodi sej, zato GET in DELETE nista podprta.
        app.MapMethods("/mcp", ["GET", "DELETE"], NotAllowed).AllowAnonymous();
        app.MapMethods("/mcp/{token}", ["GET", "DELETE"], (string token, HttpContext http) => NotAllowed(http)).AllowAnonymous();
    }

    private static IResult NotAllowed(HttpContext http)
    {
        http.Response.Headers.Allow = "POST";
        return Results.StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext http, string? urlToken, ApiTokenService tokens, McpServer server, TenantContext tenants, TenantStore store, SignetMailOptions options)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!options.Mcp.Enabled)
        {
            return Results.NotFound();
        }

        // Zaščita pred "DNS rebinding" in tujimi spletnimi stranmi: brskalnik vedno pošlje Origin, odjemalci brez brskalnika ne.
        if (!OriginAllowed(http, options))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var token = urlToken ?? BearerToken(http);
        if (await tokens.ValidateAsync(token, http.RequestAborted) is not { } apiToken)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer realm=\"SignetMail\"";
            return Results.Json(McpServer.Error(null, -32001, "Unauthorized: missing, invalid, expired or revoked access token."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // Ustavljena stranka ne more uporabljati dostopnih žetonov.
        if (store.Get(apiToken.TenantId) is { Status: not Data.TenantStatus.Active })
        {
            return Results.Json(McpServer.Error(null, -32001, "This organization is suspended."), statusCode: StatusCodes.Status403Forbidden);
        }

        // Od tu naprej so vsi podatki podatki najemnika, ki mu žeton pripada.
        using var tenantScope = tenants.Use(apiToken.TenantId);

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBodyBytes;
        }

        if (http.Request.ContentLength > MaxBodyBytes)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        JsonNode? message;
        try
        {
            using var reader = new StreamReader(http.Request.Body);
            message = JsonNode.Parse(await reader.ReadToEndAsync(http.RequestAborted));
        }
        catch (JsonException)
        {
            return Results.Json(McpServer.ParseFailure(), statusCode: StatusCodes.Status400BadRequest);
        }

        if (message is JsonArray batch)
        {
            var replies = new JsonArray();
            foreach (var item in batch)
            {
                if (await server.HandleAsync(item, apiToken, http, http.RequestAborted) is { } reply)
                {
                    replies.Add(reply);
                }
            }

            return replies.Count == 0 ? Results.Accepted() : Json(replies);
        }

        return await server.HandleAsync(message, apiToken, http, http.RequestAborted) is { } single ? Json(single) : Results.Accepted();
    }

    private static IResult Json(JsonNode node) => Results.Content(node.ToJsonString(), "application/json");

    private static string? BearerToken(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }

    private static bool OriginAllowed(HttpContext http, SignetMailOptions options)
    {
        var origin = http.Request.Headers.Origin.ToString().TrimEnd('/');
        if (origin.Length == 0)
        {
            return true;
        }

        var own = AddinEndpoints.PublicBaseUrl(http, options);
        return string.Equals(origin, own, StringComparison.OrdinalIgnoreCase)
               || string.Equals(origin, $"{http.Request.Scheme}://{http.Request.Host}", StringComparison.OrdinalIgnoreCase)
               || options.Mcp.AllowedOrigins.Any(a => string.Equals(origin, a.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }
}
