using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignetMail.Api.Portal;

/// <summary>Skupina, izbrana v pravilu ali kampanji. Ime se hrani zraven, da se prikaže tudi, ko skupine ni več v imeniku.</summary>
public sealed record AudienceGroup(string Id, string Name);

/// <summary>Shranjevanje imenovanih oseb (UPN) in skupin kot JSON v enem stolpcu.</summary>
public static class Audience
{
    public const int MaxPeople = 200;
    public const int MaxGroups = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static IReadOnlyList<string> ReadPeople(string? json) => Read<string>(json);

    public static IReadOnlyList<AudienceGroup> ReadGroups(string? json) => Read<AudienceGroup>(json);

    private static IReadOnlyList<T> Read<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Normalizirane osebe za shranjevanje: brez praznih in podvojenih, v malih črkah; null, če jih ni.</summary>
    public static string? WritePeople(IEnumerable<string>? people)
    {
        var list = (people ?? []).Select(p => p?.Trim().ToLowerInvariant() ?? "").Where(p => p.Length > 0).Distinct().Take(MaxPeople).ToList();
        return list.Count == 0 ? null : JsonSerializer.Serialize(list, Json);
    }

    public static string? WriteGroups(IEnumerable<AudienceGroup>? groups)
    {
        var list = (groups ?? [])
            .Where(g => !string.IsNullOrWhiteSpace(g.Id))
            .Select(g => new AudienceGroup(g.Id.Trim(), (g.Name ?? "").Trim()))
            .DistinctBy(g => g.Id, StringComparer.OrdinalIgnoreCase)
            .Take(MaxGroups)
            .ToList();
        return list.Count == 0 ? null : JsonSerializer.Serialize(list, Json);
    }

    /// <summary>Napaka, če so vnosi neveljavni (skupina mora imeti id v obliki GUID, oseba pa videti kot e-poštni naslov).</summary>
    public static string? Validate(IReadOnlyList<string>? people, IReadOnlyList<AudienceGroup>? groups)
    {
        if ((people?.Count ?? 0) > MaxPeople) return $"Največ {MaxPeople} oseb na pravilo; za več oseb uporabi skupino.";
        if ((groups?.Count ?? 0) > MaxGroups) return $"Največ {MaxGroups} skupin na pravilo.";
        if (people?.Any(p => string.IsNullOrWhiteSpace(p) || !p.Contains('@', StringComparison.Ordinal) || p.Length > 320) == true)
        {
            return "Vsaka oseba mora biti e-poštni naslov (UPN).";
        }

        if (groups?.Any(g => !Guid.TryParse(g.Id, out _)) == true)
        {
            return "Skupina mora imeti veljaven id (GUID).";
        }

        return null;
    }
}
