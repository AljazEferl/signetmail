namespace SignetMail.Api.Data;

/// <summary>Pomoč za drevo organizacij: predniki, potomci in podedovana polja.</summary>
public sealed class OrganizationTree
{
    private readonly Dictionary<Guid, Organization> _byId;
    private readonly ILookup<Guid?, Organization> _children;

    public OrganizationTree(IEnumerable<Organization> organizations)
    {
        _byId = organizations.ToDictionary(o => o.Id);
        _children = _byId.Values.ToLookup(o => o.ParentId);
    }

    public IReadOnlyCollection<Organization> All => _byId.Values;

    public Organization? Find(Guid id) => _byId.GetValueOrDefault(id);

    /// <summary>Organizacija in vsi njeni predniki, od nje navzgor. Varno tudi ob (napačnem) ciklu.</summary>
    public IEnumerable<Guid> SelfAndAncestors(Guid id)
    {
        var seen = new HashSet<Guid>();
        for (Guid? current = id; current is { } value && seen.Add(value) && _byId.TryGetValue(value, out var org); current = org.ParentId)
        {
            yield return value;
        }
    }

    /// <summary>Organizacija in vsi njeni potomci.</summary>
    public IEnumerable<Guid> SelfAndDescendants(Guid id)
    {
        var seen = new HashSet<Guid>();
        var stack = new Stack<Guid>([id]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!seen.Add(current) || !_byId.ContainsKey(current))
            {
                continue;
            }

            yield return current;
            foreach (var child in _children[current])
            {
                stack.Push(child.Id);
            }
        }
    }

    public bool IsSelfOrAncestor(Guid candidateAncestor, Guid organizationId) =>
        SelfAndAncestors(organizationId).Contains(candidateAncestor);

    /// <summary>Podedovana polja: najprej koren, nato vsak potomec povozi svoje vrednosti.</summary>
    public Dictionary<string, string> EffectiveFields(Guid id)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var orgId in SelfAndAncestors(id).Reverse())
        {
            foreach (var (key, value) in _byId[orgId].GetFields())
            {
                // Prazna vrednost pri otroku ne izbriše podedovane (npr. prazen logoUrl).
                if (!string.IsNullOrWhiteSpace(value) || !result.ContainsKey(key))
                {
                    result[key] = value;
                }
            }
        }

        return result;
    }
}
