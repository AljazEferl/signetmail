using SignetMail.Core.Models;

namespace SignetMail.Core.Assignment;

/// <summary>
/// Pravilo, ki določi, katero predlogo in kateri profil organizacije dobi uporabnik.
/// Vsi nastavljeni kriteriji se morajo ujemati (AND); prazni kriteriji se ignorirajo.
/// </summary>
public sealed record TemplateRule
{
    public string TemplateId { get; init; } = TemplateAssignment.DefaultTemplateId;

    /// <summary>
    /// Profil organizacije (logo, naslov, barva …) za uporabnike, ki ustrezajo pravilu.
    /// Prazno = privzeti podatki organizacije.
    /// </summary>
    public string? OrganizationId { get; init; }

    public string? Department { get; init; }
    public string? CompanyName { get; init; }

    /// <summary>Npr. "@primer.si" — ujemanje s koncem UPN.</summary>
    public string? UpnSuffix { get; init; }
}

/// <summary>Izbira za enega uporabnika: predloga in (neobvezno) profil organizacije.</summary>
public sealed record TemplateSelection(string TemplateId, string? OrganizationId);

public static class TemplateAssignment
{
    public const string DefaultTemplateId = "default";

    /// <summary>Vrne predlogo prvega ujemajočega pravila, sicer <paramref name="fallback"/>.</summary>
    public static string Resolve(UserProfile user, IEnumerable<TemplateRule> rules, string fallback = DefaultTemplateId) =>
        Select(user, rules, fallback).TemplateId;

    /// <summary>
    /// Vrne predlogo in profil organizacije prvega ujemajočega pravila,
    /// sicer <paramref name="fallbackTemplate"/> s privzeto organizacijo.
    /// </summary>
    public static TemplateSelection Select(UserProfile user, IEnumerable<TemplateRule> rules, string fallbackTemplate = DefaultTemplateId)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(rules);

        foreach (var rule in rules)
        {
            if (Matches(user, rule))
            {
                return new TemplateSelection(rule.TemplateId, Clean(rule.OrganizationId));
            }
        }

        return new TemplateSelection(fallbackTemplate, null);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Pravilo brez kriterijev se ujema z vsemi (uporabno kot zadnje "catch-all" pravilo).
    private static bool Matches(UserProfile user, TemplateRule rule)
    {
        if (!string.IsNullOrWhiteSpace(rule.Department) && !Same(user.Department, rule.Department))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(rule.CompanyName) && !Same(user.CompanyName, rule.CompanyName))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(rule.UpnSuffix)
            && !user.UserPrincipalName.EndsWith(rule.UpnSuffix.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static bool Same(string? value, string expected) =>
        string.Equals(value?.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
}
