using SignetMail.Api.Signatures;
using SignetMail.Core.Assignment;

namespace SignetMail.Api.Tests;

public sealed class ConfigurationValidatorTests
{
    private static readonly string[] Templates = ["default", "compact"];

    [Fact]
    public void Valid_configuration_has_no_errors()
    {
        var options = new SignetMailOptions
        {
            Rules = [new TemplateRule { TemplateId = "compact", OrganizationId = "Energija" }, new TemplateRule()],
            Organizations = new() { ["energija"] = new() { ["name"] = "E" } },
        };

        Assert.Empty(ConfigurationValidator.Validate(options, Templates));
    }

    [Fact]
    public void Reports_missing_templates_and_organizations()
    {
        var options = new SignetMailOptions
        {
            DefaultTemplate = "manjka",
            Rules = [new TemplateRule { TemplateId = "tudi-manjka", OrganizationId = "neznana" }],
        };

        var errors = ConfigurationValidator.Validate(options, Templates);

        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, e => e.Contains("DefaultTemplate 'manjka'"));
        Assert.Contains(errors, e => e.Contains("Rules:0: predloga 'tudi-manjka'"));
        Assert.Contains(errors, e => e.Contains("Rules:0: profil organizacije 'neznana'"));
    }
}
