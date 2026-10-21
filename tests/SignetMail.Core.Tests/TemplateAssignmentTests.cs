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
        CompanyName = "Acme",
    };

    private static readonly DateTimeOffset Start = new(2026, 10, 5, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);

    private static TemplateRule[] Campaign() =>
    [
        new() { TemplateId = "akcija", Department = "Finance", StartsUtc = Start, EndsUtc = End },
        new() { TemplateId = "default" },
    ];

    [Fact]
    public void Rule_is_active_from_start_inclusive_until_end_exclusive()
    {
        var rule = Campaign()[0];

        Assert.False(rule.IsActiveAt(Start.AddTicks(-1)));
        Assert.True(rule.IsActiveAt(Start));
        Assert.True(rule.IsActiveAt(End.AddTicks(-1)));
        Assert.False(rule.IsActiveAt(End));
    }

    [Fact]
    public void Campaign_wins_only_inside_its_window_and_default_applies_before_and_after()
    {
        Assert.Equal("default", TemplateAssignment.Resolve(Finance, Campaign(), now: Start.AddDays(-1)));
        Assert.Equal("akcija", TemplateAssignment.Resolve(Finance, Campaign(), now: Start.AddDays(1)));
        Assert.Equal("default", TemplateAssignment.Resolve(Finance, Campaign(), now: End));
        Assert.Equal("default", TemplateAssignment.Resolve(Finance, Campaign(), now: End.AddDays(30)));
    }

    [Fact]
    public void Open_ended_windows_and_missing_time_are_handled()
    {
        TemplateRule[] fromOnly = [new() { TemplateId = "x", StartsUtc = Start }, new() { TemplateId = "default" }];
        TemplateRule[] untilOnly = [new() { TemplateId = "y", EndsUtc = End }, new() { TemplateId = "default" }];

        Assert.Equal("default", TemplateAssignment.Resolve(Finance, fromOnly, now: Start.AddSeconds(-1)));
        Assert.Equal("x", TemplateAssignment.Resolve(Finance, fromOnly, now: Start.AddYears(5)));
        Assert.Equal("y", TemplateAssignment.Resolve(Finance, untilOnly, now: End.AddYears(-5)));
        Assert.Equal("default", TemplateAssignment.Resolve(Finance, untilOnly, now: End));

        // Brez časa se okno ne upošteva (obstoječi klici).
        Assert.Equal("akcija", TemplateAssignment.Resolve(Finance, Campaign()));
    }

    [Fact]
    public void First_matching_rule_wins()
    {
        TemplateRule[] rules =
        [
            new() { TemplateId = "it", Department = "Informatika" },
            new() { TemplateId = "finance", Department = "finance" },
            new() { TemplateId = "acme", CompanyName = "Acme" },
        ];

        Assert.Equal("finance", TemplateAssignment.Resolve(Finance, rules));
    }

    [Fact]
    public void All_criteria_in_a_rule_must_match()
    {
        TemplateRule[] rules = [new() { TemplateId = "x", Department = "Finance", UpnSuffix = "@skupina-primer.si" }];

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

    [Fact]
    public void People_and_groups_are_alternatives_within_one_criterion()
    {
        var member = Finance with { GroupIds = ["G-1"] };
        var stranger = Finance with { UserPrincipalName = "nekdo@primer.si", GroupIds = ["G-9"] };

        var byGroup = new[] { new TemplateRule { TemplateId = "t", GroupIds = ["g-1"] } };
        Assert.Equal("t", TemplateAssignment.Resolve(member, byGroup));
        Assert.Equal("default", TemplateAssignment.Resolve(stranger, byGroup));

        var byPerson = new[] { new TemplateRule { TemplateId = "t", UserPrincipalNames = ["ANA@primer.si"] } };
        Assert.Equal("t", TemplateAssignment.Resolve(Finance, byPerson));
        Assert.Equal("default", TemplateAssignment.Resolve(stranger, byPerson));

        var either = new[] { new TemplateRule { TemplateId = "t", UserPrincipalNames = ["nekdo@primer.si"], GroupIds = ["g-1"] } };
        Assert.Equal("t", TemplateAssignment.Resolve(member, either));
        Assert.Equal("t", TemplateAssignment.Resolve(stranger, either));
        Assert.Equal("default", TemplateAssignment.Resolve(Finance, either));
    }

    [Fact]
    public void Named_audience_is_combined_with_other_criteria_using_and()
    {
        var member = Finance with { GroupIds = ["g-1"] };
        var rule = new[] { new TemplateRule { TemplateId = "t", GroupIds = ["g-1"], Department = "Sales" } };
        Assert.Equal("default", TemplateAssignment.Resolve(member, rule));
        var matching = new[] { new TemplateRule { TemplateId = "t", GroupIds = ["g-1"], Department = "Finance" } };
        Assert.Equal("t", TemplateAssignment.Resolve(member, matching));
    }
}

public sealed class TemplateSelectionTests
{
    private static readonly UserProfile Energy = new()
    {
        Id = "4",
        UserPrincipalName = "tina@primer-trgovina.si",
        CompanyName = "Primer Trgovina d.o.o.",
    };

    [Fact]
    public void Select_returns_template_and_trimmed_organization_of_first_match()
    {
        TemplateRule[] rules =
        [
            new() { TemplateId = "compact", OrganizationId = "  primer-trgovina ", CompanyName = "Primer Trgovina d.o.o." },
            new() { TemplateId = "default" },
        ];

        Assert.Equal(new TemplateSelection("compact", "primer-trgovina"), TemplateAssignment.Select(Energy, rules));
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
        ["address"] = "Vzorčna ulica 12, 2000 Maribor",
        ["accentColor"] = "#0f766e",
    };

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Profiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["primer-trgovina"] = new Dictionary<string, string> { ["name"] = "Primer Trgovina d.o.o.", ["logoUrl"] = "https://x/e.png" },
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
        var result = OrganizationProfiles.Resolve(Defaults, Profiles, "PRIMER-TRGOVINA");

        Assert.Equal("Primer Trgovina d.o.o.", result["name"]);
        Assert.Equal("https://x/e.png", result["logoUrl"]);
        Assert.Equal("Vzorčna ulica 12, 2000 Maribor", result["address"]);
    }

    [Fact]
    public void Unknown_organization_throws()
    {
        Assert.Throws<KeyNotFoundException>(() => OrganizationProfiles.Resolve(Defaults, Profiles, "ne-obstaja"));
    }
}
