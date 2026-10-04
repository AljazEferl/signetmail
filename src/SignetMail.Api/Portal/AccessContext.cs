using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SignetMail.Api.Data;

namespace SignetMail.Api.Portal;

/// <summary>Prijavljena oseba v portalu. Vloge se ujemajo po UPN (male črke) ali Entra object id.</summary>
public sealed record PortalUser(string Upn, string? ObjectId, string DisplayName, IReadOnlyList<string>? GroupIds = null, bool GroupsOverage = false)
{
    private const string ObjectIdClaim = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    /// <summary>
    /// Po čem se ujemajo dodeljene vloge: UPN, Entra object id in object id-ji varnostnih skupin iz žetona
    /// (zahteva zahtevek "groups" v registraciji aplikacije). Tako lahko vlogo dodelimo skupini, ne vsakemu posebej.
    /// </summary>
    public IReadOnlyList<string> PrincipalKeys =>
        BuildKeys();

    private List<string> BuildKeys()
    {
        var keys = new List<string> { Upn };
        if (ObjectId is not null)
        {
            keys.Add(ObjectId);
        }

        if (GroupIds is not null)
        {
            keys.AddRange(GroupIds);
        }

        return keys;
    }

    public static PortalUser? From(ClaimsPrincipal principal)
    {
        var upn = principal.FindFirstValue("preferred_username")
                  ?? principal.FindFirstValue(ClaimTypes.Upn)
                  ?? principal.FindFirstValue("upn")
                  ?? principal.FindFirstValue(ClaimTypes.Email)
                  ?? principal.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(upn) || !upn.Contains('@'))
        {
            return null;
        }

        var objectId = principal.FindFirstValue(ObjectIdClaim) ?? principal.FindFirstValue("oid");
        var name = principal.FindFirstValue("name") ?? upn;
        var groups = principal.FindAll("groups")
            .Select(c => c.Value.Trim().ToLowerInvariant())
            .Where(v => Guid.TryParse(v, out _))
            .Distinct()
            .ToList();
        // Pri zelo velikem številu skupin Entra zahtevek "groups" izpusti in vstavi "_claim_names" (preseganje omejitve).
        var overage = principal.HasClaim(c => c.Type == "_claim_names" && c.Value.Contains("groups", StringComparison.OrdinalIgnoreCase))
                      || principal.HasClaim("hasgroups", "true");
        return new PortalUser(upn.Trim().ToLowerInvariant(), objectId?.Trim().ToLowerInvariant(), name, groups, overage);
    }
}

/// <summary>
/// Pravice prijavljene osebe, naložene enkrat na zahtevo.
/// Vloga na organizaciji velja tudi za vse organizacije pod njo; vloga na podpisu samo za ta podpis.
/// Učinkovita vloga je največja izmed: globalne, na organizaciji ali kateremkoli predniku, in (za podpis) na podpisu.
/// </summary>
public sealed class AccessContext
{
    private readonly List<RoleAssignment> _mine;
    private readonly Dictionary<Guid, Guid> _templateOrganization;

    private AccessContext(PortalUser user, List<RoleAssignment> mine, OrganizationTree tree, Dictionary<Guid, Guid> templateOrganization)
    {
        User = user;
        _mine = mine;
        Tree = tree;
        _templateOrganization = templateOrganization;
        GlobalRole = mine.Where(a => a.ScopeType == ScopeType.Global).Select(a => a.Role).DefaultIfEmpty(PortalRole.None).Max();
    }

    public PortalUser User { get; }
    public OrganizationTree Tree { get; }
    public PortalRole GlobalRole { get; }
    public bool IsOwner => GlobalRole >= PortalRole.Owner;

    public static async Task<AccessContext> LoadAsync(SignetMailDbContext db, PortalUser user, CancellationToken cancellationToken)
    {
        var keys = user.PrincipalKeys.ToList();
        var mine = await db.RoleAssignments.AsNoTracking().Where(a => keys.Contains(a.Principal)).ToListAsync(cancellationToken);
        var organizations = await db.Organizations.AsNoTracking().ToListAsync(cancellationToken);
        var templateOrganization = await db.Templates.AsNoTracking()
            .Select(t => new { t.Id, t.OrganizationId })
            .ToDictionaryAsync(t => t.Id, t => t.OrganizationId, cancellationToken);
        return new AccessContext(user, mine, new OrganizationTree(organizations), templateOrganization);
    }

    /// <summary>Za teste in orodja brez baze.</summary>
    public static AccessContext Create(PortalUser user, IEnumerable<RoleAssignment> assignments, IEnumerable<Organization> organizations, IReadOnlyDictionary<Guid, Guid> templateOrganization) =>
        new(user, [.. assignments.Where(a => user.PrincipalKeys.Contains(a.Principal))], new OrganizationTree(organizations), new Dictionary<Guid, Guid>(templateOrganization));

    /// <summary>Vloga, ki je dosežena že brez dodeljevanja (za odločitev "ali sploh kaj vidi").</summary>
    public bool HasAnyRole => _mine.Count > 0;

    public PortalRole RoleForOrganization(Guid organizationId)
    {
        var chain = Tree.SelfAndAncestors(organizationId).ToHashSet();
        var scoped = _mine
            .Where(a => a.ScopeType == ScopeType.Organization && a.ScopeId is { } id && chain.Contains(id))
            .Select(a => a.Role)
            .DefaultIfEmpty(PortalRole.None)
            .Max();
        return Max(GlobalRole, scoped);
    }

    public PortalRole RoleForTemplate(Guid templateId)
    {
        var viaOrganization = _templateOrganization.TryGetValue(templateId, out var organizationId)
            ? RoleForOrganization(organizationId)
            : GlobalRole;
        var direct = _mine
            .Where(a => a.ScopeType == ScopeType.Template && a.ScopeId == templateId)
            .Select(a => a.Role)
            .DefaultIfEmpty(PortalRole.None)
            .Max();
        return Max(viaOrganization, direct);
    }

    public bool Can(PortalRole required, ScopeType scopeType, Guid? scopeId) => scopeType switch
    {
        ScopeType.Global => GlobalRole >= required,
        ScopeType.Organization => scopeId is { } org && RoleForOrganization(org) >= required,
        ScopeType.Template => scopeId is { } tpl && RoleForTemplate(tpl) >= required,
        _ => false,
    };

    /// <summary>Organizacije, kjer oseba kaj vidi (vloga ali vsaj en podpis z vlogo), in njihovi predniki za navigacijo.</summary>
    public IReadOnlySet<Guid> VisibleOrganizations()
    {
        var visible = new HashSet<Guid>();
        foreach (var organization in Tree.All)
        {
            if (RoleForOrganization(organization.Id) >= PortalRole.Viewer)
            {
                visible.Add(organization.Id);
            }
        }

        foreach (var assignment in _mine.Where(a => a.ScopeType == ScopeType.Template && a.ScopeId is not null))
        {
            if (_templateOrganization.TryGetValue(assignment.ScopeId!.Value, out var organizationId))
            {
                visible.Add(organizationId);
            }
        }

        foreach (var id in visible.ToList())
        {
            visible.UnionWith(Tree.SelfAndAncestors(id));
        }

        return visible;
    }

    private static PortalRole Max(PortalRole a, PortalRole b) => a >= b ? a : b;
}
