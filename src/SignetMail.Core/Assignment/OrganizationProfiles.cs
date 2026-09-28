namespace SignetMail.Core.Assignment;

/// <summary>
/// Profili organizacij: privzeti podatki (<c>org.*</c> v predlogi) + profili po id-ju,
/// ki privzete vrednosti le dopolnijo ali povozijo. Tako za hčerinsko podjetje
/// nastaviš samo tisto, kar se razlikuje (npr. ime in logo), naslov pa se podeduje.
/// </summary>
public static class OrganizationProfiles
{
    public static IReadOnlyDictionary<string, string> Resolve(
        IReadOnlyDictionary<string, string>? defaults,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? profiles,
        string? organizationId)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (defaults is not null)
        {
            foreach (var (key, value) in defaults)
            {
                result[key] = value;
            }
        }

        if (string.IsNullOrWhiteSpace(organizationId))
        {
            return result;
        }

        if (profiles is null || !profiles.TryGetValue(organizationId.Trim(), out var profile))
        {
            throw new KeyNotFoundException($"Profil organizacije '{organizationId}' ne obstaja.");
        }

        foreach (var (key, value) in profile)
        {
            result[key] = value;
        }

        return result;
    }
}
