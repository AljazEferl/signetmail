using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;

namespace SignetMail.Api.Mcp;

/// <summary>Ustvarjanje in preverjanje dostopnih žetonov za povezave (MCP). V bazi je samo razpršek žetona.</summary>
public sealed class ApiTokenService(SignetMailDbContext db, TimeProvider time)
{
    public const string TokenPrefix = "smt_";

    /// <summary>Najdaljši žeton, ki ga sploh preverjamo (zaščita pred velikimi vnosi).</summary>
    private const int MaxTokenLength = 128;

    private static readonly TimeSpan LastUsedGranularity = TimeSpan.FromMinutes(1);

    /// <summary>Nov naključen žeton: "smt_" + 32 naključnih bajtov (base64url).</summary>
    public static string GenerateToken() =>
        TokenPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static string DisplayPrefix(string token) => token[..Math.Min(token.Length, TokenPrefix.Length + 4)];

    public static bool LooksLikeToken(string? value) =>
        value is { Length: > 8 and <= MaxTokenLength } && value.StartsWith(TokenPrefix, StringComparison.Ordinal);

    /// <summary>Ustvari žeton in ga shrani. Vrne čisti žeton (samo zdaj ga je mogoče videti) in zapis.</summary>
    public async Task<(string Token, ApiToken Entity)> CreateAsync(string name, string createdBy, int? expiresInDays, bool canWrite = false, CancellationToken cancellationToken = default)
    {
        var token = GenerateToken();
        var now = time.GetUtcNow().UtcDateTime;
        var entity = new ApiToken
        {
            Name = name.Trim(),
            TokenHash = Hash(token),
            Prefix = DisplayPrefix(token),
            CreatedBy = createdBy,
            CreatedUtc = now,
            ExpiresUtc = expiresInDays is { } days ? now.AddDays(days) : null,
            CanWrite = canWrite,
        };
        db.ApiTokens.Add(entity);
        db.AddAudit(createdBy, "connection.create", "ApiToken", entity.Id, null,
            $"Access token created for connections (MCP): {entity.Name} ({entity.Prefix}…), {(canWrite ? "can prepare changes (drafts)" : "read-only")}, " +
            $"{(entity.ExpiresUtc is { } e ? "expires " + e.ToString("yyyy-MM-dd") : "no expiry")}");
        await db.SaveChangesAsync(cancellationToken);
        return (token, entity);
    }

    /// <summary>Veljaven (nepreklican, nepotekel) žeton ali null. Čas zadnje uporabe se posodobi največ enkrat na minuto.</summary>
    public async Task<ApiToken?> ValidateAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (!LooksLikeToken(token))
        {
            return null;
        }

        var hash = Hash(token!);
        // Žeton določa najemnika, zato ga iščemo mimo filtra najemnika.
        var entity = await db.ApiTokens.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        if (entity is null || entity.RevokedUtc is not null || (entity.ExpiresUtc is { } expires && expires <= now))
        {
            return null;
        }

        if (entity.LastUsedUtc is not { } last || now - last >= LastUsedGranularity)
        {
            entity.LastUsedUtc = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        return entity;
    }
}
