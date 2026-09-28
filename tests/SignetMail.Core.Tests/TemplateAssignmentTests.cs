using SignetMail.Core.Assignment;
using SignetMail.Core.Models;

namespace SignetMail.Core.Tests;

public sealed class TemplateAssignmentTests
{
    private static readonly UserProfile Finance = new()
    {
        Id = "1",
        UserPrincipalName = "ana@primer.si",
        Department = "Finance",
        CompanyName = "Primer",
    };

    [Fact]
    public void First_matching_rule_wins()
    {
        TemplateRule[] rules =
        [
            new() { TemplateId = "it", Department = "Informatika" },
            new() { TemplateId = "finance", Department = "finance" },
            new() { TemplateId = "acme", CompanyName = "Primer" },
        ];

        Assert.Equal("finance", TemplateAssignment.Resolve(Finance, rules));
    }

    [Fact]
    public void All_criteria_in_a_rule_must_match()
    {
        TemplateRule[] rules = [new() { TemplateId = "x", Department = "Finance", UpnSuffix = "@primer.si" }];

        Assert.Equal("default", TemplateAssignment.Resolve(Finance, rules));
    }

    [Fact]
    public void Rule_without_criteria_matches_everyone()
    {
        TemplateRule[] rules = [new() { TemplateId = "vsi" }];

        Assert.Equal("vsi", TemplateAssignment.Resolve(Finance, rules));
    }

    [Fact]
    public void Falls_back_when_nothing_matches()
    {
        TemplateRule[] rules = [new() { TemplateId = "it", Department = "Informatika" }];

        Assert.Equal("rezerva", TemplateAssignment.Resolve(Finance, rules, "rezerva"));
    }
}

public sealed class TemplateSelectionTests
{
    private static readonly UserProfile Energy = new()
    {
        Id = "4",
        UserPrincipalName = "tina@primer-energija.si",
        CompanyName = "Primer Energija d.o.o.",
    };

    [Fact]
    public void Select_returns_template_and_trimmed_organization_of_first_match()
    {
        TemplateRule[] rules =
        [
            new() { TemplateId = "compact", OrganizationId = "  primer-energija ", CompanyName = "Primer Energija d.o.o." },
            new() { TemplateId = "default" },
        ];

        Assert.Equal(new TemplateSelection("compact", "primer-energija"), TemplateAssignment.Select(Energy, rules));
    }

    [Fact]
    public void Select_uses_default_organization_when_rule_has_none_or_nothing_matches()
    {
        Assert.Equal(new TemplateSelection("default", null),
            TemplateAssignment.Select(Energy, [new TemplateRule { TemplateId = "default", OrganizationId = " " }]));
        Assert.Equal(new TemplateSelection("rezerva", null),
            TemplateAssignment.Select(Energy, [new TemplateRule { TemplateId = "x", Department = "IT" }], "rezerva"));
    }
}

public sealed class OrganizationProfilesTests
{
    private static readonly Dictionary<string, string> Defaults = new()
    {
        ["name"] = "Primer d.o.o.",
        ["address"] = "Obrežna ulica 170, 2000 Maribor",
        ["accentColor"] = "#0f766e",
    };

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Profiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["primer-energija"] = new Dictionary<string, string> { ["name"] = "Primer Energija d.o.o.", ["logoUrl"] = "https://x/e.png" },
    };

    [Fact]
    public void Without_organization_returns_defaults()
    {
        var result = OrganizationProfiles.Resolve(Defaults, Profiles, null);

        Assert.Equal("Primer d.o.o.", result["name"]);
        Assert.False(result.ContainsKey("logoUrl"));
    }

    [Fact]
    public void Profile_overrides_and_extends_defaults()
    {
        var result = OrganizationProfiles.Resolve(Defaults, Profiles, "PRIMER-ENERGIJA");

        Assert.Equal("Primer Energija d.o.o.", result["name"]);
        Assert.Equal("https://x/e.png", result["logoUrl"]);
        Assert.Equal("Obrežna ulica 170, 2000 Maribor", result["address"]);
    }

    [Fact]
    public void Unknown_organization_throws()
    {
        Assert.Throws<KeyNotFoundException>(() => OrganizationProfiles.Resolve(Defaults, Profiles, "ne-obstaja"));
    }
}
