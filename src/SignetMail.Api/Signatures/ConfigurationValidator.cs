namespace SignetMail.Api.Signatures;

/// <summary>
/// Preveri, da se pravila sklicujejo na obstoječe predloge in profile organizacij.
/// Napaka ustavi zagon — bolje kot podpisi, ki v produkciji tiho padejo za del uporabnikov.
/// </summary>
public static class ConfigurationValidator
{
    public static IReadOnlyList<string> Validate(SignetMailOptions options, IReadOnlyCollection<string> templateIds)
    {
        var templates = new HashSet<string>(templateIds, StringComparer.OrdinalIgnoreCase);
        var organizations = new HashSet<string>(options.Organizations.Keys, StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();

        if (!templates.Contains(options.DefaultTemplate))
        {
            errors.Add($"SignetMail:DefaultTemplate '{options.DefaultTemplate}' ne obstaja v mapi s predlogami.");
        }

        for (var i = 0; i < options.Rules.Count; i++)
        {
            var rule = options.Rules[i];
            if (!templates.Contains(rule.TemplateId))
            {
                errors.Add($"SignetMail:Rules:{i}: predloga '{rule.TemplateId}' ne obstaja.");
            }

            if (!string.IsNullOrWhiteSpace(rule.OrganizationId) && !organizations.Contains(rule.OrganizationId.Trim()))
            {
                errors.Add($"SignetMail:Rules:{i}: profil organizacije '{rule.OrganizationId}' ni v SignetMail:Organizations.");
            }
        }

        return errors;
    }
}
