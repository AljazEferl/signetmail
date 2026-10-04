using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace SignetMail.Api.Auth;

/// <summary>
/// Prijava v portal z Google računom (Google Identity Services → ID token). API preveri podpis prek Googlovih javnih ključev,
/// izdajatelja, prejemnika (naš OAuth Client ID), preverjen e-naslov in domeno gostitelja (<c>hd</c>).
/// </summary>
public static class GoogleSignIn
{
    public const string SchemeName = "GoogleBearer";

    private static readonly string[] Issuers = ["https://accounts.google.com", "accounts.google.com"];

    public static void AddGoogleSignIn(this AuthenticationBuilder auth, GoogleOptions google) =>
        auth.AddJwtBearer(SchemeName, options =>
        {
            options.Authority = "https://accounts.google.com";
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuers = Issuers,
                ValidAudience = google.ClientId,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(2),
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (!IsAllowed(context.Principal, google.AllowedDomains))
                    {
                        context.Fail("Google račun ni dovoljen (e-naslov ni preverjen ali domena ni na seznamu).");
                    }

                    return Task.CompletedTask;
                },
            };
        });

    /// <summary>Preverjen e-naslov in domena (zahtevek hd, ki se ujema z domeno naslova) na seznamu dovoljenih domen.</summary>
    public static bool IsAllowed(ClaimsPrincipal? principal, IReadOnlyCollection<string> allowedDomains)
    {
        if (principal is null || allowedDomains.Count == 0)
        {
            return false;
        }

        var email = principal.FindFirstValue("email");
        var hd = principal.FindFirstValue("hd");
        var verified = string.Equals(principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        if (!verified || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(hd))
        {
            return false;
        }

        var domain = email[(email.LastIndexOf('@') + 1)..];
        return string.Equals(domain, hd, StringComparison.OrdinalIgnoreCase)
               && allowedDomains.Contains(hd, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Samo za izbiro sheme: ali žeton (še nepreverjen) izdaja Google. Preverjanje opravi izbrana shema.</summary>
    public static bool LooksLikeGoogleToken(string authorizationHeader)
    {
        const string prefix = "Bearer ";
        if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = authorizationHeader[prefix.Length..].Trim().Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        try
        {
            using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(parts[1]));
            return payload.RootElement.TryGetProperty("iss", out var iss)
                   && iss.ValueKind == JsonValueKind.String
                   && Issuers.Contains(iss.GetString(), StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return false;
        }
    }
}
