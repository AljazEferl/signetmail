using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignetMail.Api.Addin;
using SignetMail.Api.Data;
using SignetMail.Api.Mcp;
using SignetMail.Api.Signatures;

namespace SignetMail.Api.Portal;

public sealed record ApiTokenDto(
    Guid Id, string Name, string Prefix, string CreatedBy, DateTime CreatedUtc, DateTime? ExpiresUtc, DateTime? LastUsedUtc, DateTime? RevokedUtc, bool CanWrite)
{
    public static ApiTokenDto From(ApiToken t) => new(
        t.Id, t.Name, t.Prefix, t.CreatedBy, RuleSchedule.AsUtc(t.CreatedUtc)!.Value,
        RuleSchedule.AsUtc(t.ExpiresUtc), RuleSchedule.AsUtc(t.LastUsedUtc), RuleSchedule.AsUtc(t.RevokedUtc), t.CanWrite);
}

public sealed record ConnectionsDto(bool Enabled, string Endpoint, IReadOnlyList<ApiTokenDto> Tokens);

public sealed record CreateTokenInput(string? Name, int? ExpiresInDays, bool CanWrite = false);

/// <summary>Odgovor ob ustvarjanju: žeton je viden samo tukaj.</summary>
public sealed record CreatedTokenDto(ApiTokenDto Token, string Secret, string Endpoint, string UrlWithToken);

public static partial class PortalEndpoints
{
    private const int MaxTokenNameLength = 100;
    private const int MaxTokenDays = 3650;

    private static void MapConnections(RouteGroupBuilder portal)
    {
        portal.MapGet("/connections", async (HttpContext http, SignetMailDbContext db, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            if (!Access(http).IsOwner)
            {
                return Forbidden("Connections are managed by an Owner.");
            }

            var tokens = await db.ApiTokens.AsNoTracking().OrderByDescending(t => t.CreatedUtc).ToListAsync(ct);
            return Results.Ok(new ConnectionsDto(
                options.Value.Mcp.Enabled,
                AddinEndpoints.PublicBaseUrl(http, options.Value) + "/mcp",
                [.. tokens.Select(ApiTokenDto.From)]));
        });

        portal.MapPost("/connections/tokens", async (CreateTokenInput input, HttpContext http, ApiTokenService tokens, IOptions<SignetMailOptions> options, CancellationToken ct) =>
        {
            var access = Access(http);
            if (!access.IsOwner)
            {
                return Forbidden("Connections are managed by an Owner.");
            }

            if (!options.Value.Mcp.Enabled)
            {
                return Problem(404, "Connections (MCP) are switched off (SignetMail:Mcp:Enabled).");
            }

            var name = input.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxTokenNameLength)
            {
                return Problem(400, $"The name is required (up to {MaxTokenNameLength} characters), e.g. the tool or person using the token.");
            }

            if (input.ExpiresInDays is { } days && (days < 1 || days > MaxTokenDays))
            {
                return Problem(400, $"Expiry must be between 1 and {MaxTokenDays} days (leave empty for no expiry).");
            }

            var (secret, entity) = await tokens.CreateAsync(name, Actor(access), input.ExpiresInDays, input.CanWrite, ct);
            http.Response.Headers.CacheControl = "no-store";
            var endpoint = AddinEndpoints.PublicBaseUrl(http, options.Value) + "/mcp";
            return Results.Ok(new CreatedTokenDto(ApiTokenDto.From(entity), secret, endpoint, $"{endpoint}/{secret}"));
        });

        portal.MapDelete("/connections/tokens/{id:guid}", async (Guid id, HttpContext http, SignetMailDbContext db, CancellationToken ct) =>
        {
            var access = Access(http);
            if (!access.IsOwner)
            {
                return Forbidden("Connections are managed by an Owner.");
            }

            var token = await db.ApiTokens.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (token is null)
            {
                return Problem(404, "The token does not exist.");
            }

            if (token.RevokedUtc is null)
            {
                token.RevokedUtc = DateTime.UtcNow;
                db.AddAudit(Actor(access), "connection.revoke", "ApiToken", token.Id, null,
                    $"Access token revoked: {token.Name} ({token.Prefix}…)");
                await db.SaveChangesAsync(ct);
            }

            return Results.NoContent();
        });
    }
}
