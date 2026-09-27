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
