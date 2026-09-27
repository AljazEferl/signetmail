using System.Security.Claims;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

/// <summary>
/// Iz prijavljene identitete najde uporabnika v imeniku. Podpira tri vire:
/// Entra žeton (add-in, portal) → oid ali UPN,
/// Kerberos/Negotiate (agent) → DOMENA\sam ali sam@REALM,
/// razvojna glava → UPN.
/// </summary>
public sealed class UserResolver(UserDirectory directory)
{
    private const string ObjectIdClaim = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    public UserProfile? Resolve(ClaimsPrincipal principal)
    {
        var objectId = principal.FindFirstValue(ObjectIdClaim) ?? principal.FindFirstValue("oid");
        if (objectId is not null && directory.FindById(objectId) is { } byId)
        {
            return byId;
        }

        var upn = principal.FindFirstValue("preferred_username")
                  ?? principal.FindFirstValue(ClaimTypes.Upn)
                  ?? principal.FindFirstValue("upn");
        if (upn is not null && directory.FindByUpn(upn) is { } byUpn)
        {
            return byUpn;
        }

        return ResolveWindowsName(principal.Identity?.Name);
    }

    private UserProfile? ResolveWindowsName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // Windows: "Primer\ana.novak"
        var backslash = name.IndexOf('\\', StringComparison.Ordinal);
        if (backslash >= 0)
        {
            return directory.FindBySamAccountName(name[(backslash + 1)..]);
        }

        // Linux Kerberos: "ana.novak@PRIMER.LOCAL" — lahko je tudi pravi UPN.
        var at = name.IndexOf('@', StringComparison.Ordinal);
        if (at > 0)
        {
            return directory.FindByUpn(name) ?? directory.FindBySamAccountName(name[..at]);
        }

        return directory.FindBySamAccountName(name);
    }
}
