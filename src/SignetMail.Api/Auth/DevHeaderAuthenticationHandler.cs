using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Auth;

/// <summary>
/// SAMO za lokalni razvoj: identiteto prebere iz glave <c>X-SignetMail-Dev-User: upn</c>.
/// Registrira se le, ko je okolje Development in je vklopljen SignetMail:EnableDevelopmentAuth.
/// </summary>
public sealed class DevHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "SignetMailDev";
    public const string HeaderName = "X-SignetMail-Dev-User";

    /// <summary>Neobvezno: object id-ji skupin, ločeni z vejico (za preizkus vlog, dodeljenih skupinam).</summary>
    public const string GroupsHeaderName = "X-SignetMail-Dev-Groups";

    /// <summary>Neobvezno: Entra tenant ID kot zahtevek "tid" (za preizkus večnajemniškega načina).</summary>
    public const string TenantHeaderName = "X-SignetMail-Dev-Tenant";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var value = Request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim> { new("preferred_username", value.Trim()) };
        foreach (var group in Request.Headers[GroupsHeaderName].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            claims.Add(new Claim("groups", group));
        }

        if (Request.Headers[TenantHeaderName].ToString() is { Length: > 0 } tid)
        {
            claims.Add(new Claim("tid", tid.Trim()));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
