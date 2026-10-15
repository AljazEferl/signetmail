using SignetMail.Core.Import;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

public sealed class SignatureImporterTests
{
    private static readonly UserProfile Ana = new()
    {
        Id = "1",
        UserPrincipalName = "ana.novak@primer.si",
        DisplayName = "Ana Novak",
        GivenName = "Ana",
        Surname = "Novak",
        JobTitle = "Vodja informatike",
        Department = "Informatika",
        CompanyName = "Primer d.o.o.",
        Mail = "ana.novak@primer.si",
        MobilePhone = "+386 41 123 456",
        BusinessPhone = "+386 2 300 50 00",
    };

    private static readonly Dictionary<string, string> Org = new()
    {
        ["name"] = "Primer d.o.o.",
        ["address"] = "Obrežna ulica 170, 2000 Maribor",
        ["web"] = "www.primer.si",
    };

    private const string OutlookSignature = """
        <html><head><style>.x{color:red}</style></head><body>
        <table cellpadding=0 cellspacing=0 style="font-family:Arial;mso-line-height-rule:exactly"><tr><td><img src="https://primer.si/logo.png" width=80></td>
        <td><p class=MsoNormal><b>Ana Novak</b><o:p></o:p></p><p>Vodja informatike</p>
        <p>T: <a href="tel:+38623005000">+386 2 300 50 00</a></p><p>M: +386 41 123 456</p>
        <p><a href="mailto:ana.novak@primer.si">ana.novak@primer.si</a></p>
        <p>Primer d.o.o.<br>Obrežna ulica 170, 2000 Maribor<br>www.primer.si</p></td></tr></table></body></html>
        """;

    [Fact]
    public void Sample_person_and_organization_values_become_variables()
    {
        var result = SignatureImporter.Convert(OutlookSignature, Ana, Org);

        Assert.Contains("<b>{{ user.displayName }}</b>", result.Html);
        Assert.Contains("mailto:{{ user.mail }}", result.Html);
        Assert.Contains("{{ org.name }}", result.Html);
        Assert.Contains("{{ org.address }}", result.Html);
        Assert.Contains("{{ org.web }}", result.Html);
        Assert.Contains("tel:{{ user.businessPhone | replace: ' ', '' }}", result.Html);
        Assert.DoesNotContain("Ana Novak", result.Html);
        Assert.DoesNotContain("+386 41 123 456", result.Html);
        Assert.Contains(result.Replacements, r => r.Variable == "user.mobilePhone");
        // Logotip ostane, saj je slika; uvožen HTML ne vsebuje ostankov Worda.
        Assert.Contains("<img src=\"https://primer.si/logo.png\"", result.Html);
        Assert.DoesNotContain("MsoNormal", result.Html);
        Assert.DoesNotContain("<style", result.Html);
    }

    [Fact]
    public void Optional_lines_are_wrapped_so_empty_fields_leave_no_label_behind()
    {
        var result = SignatureImporter.Convert(OutlookSignature, Ana, Org);

        Assert.Contains("{% if user.jobTitle %}<p>{{ user.jobTitle }}</p>{% endif %}", result.Html);
        Assert.Contains("{% if user.businessPhone %}<p>T: ", result.Html);
        Assert.Contains("{% if user.mobilePhone %}<p>M: {{ user.mobilePhone }}</p>{% endif %}", result.Html);
        // Obvezna polja (ime, e-pošta) niso pogojna.
        Assert.DoesNotContain("{% if user.displayName", result.Html);
        Assert.DoesNotContain("{% if user.mail", result.Html);
    }

    [Fact]
    public void Imported_template_renders_correctly_for_a_person_with_and_without_optional_data()
    {
        var result = SignatureImporter.Convert(OutlookSignature, Ana, Org);
        var renderer = new LiquidSignatureRenderer();
        var compiled = renderer.Compile(new SignatureTemplateSource { Id = "import", NewHtml = result.Html, NewText = result.Text });
        var org = new Dictionary<string, string>(Org) { ["name"] = "Drugo d.o.o." };
        var spela = new UserProfile { Id = "2", UserPrincipalName = "ana@primer.si", DisplayName = "Špela Žužek", Mail = "ana@primer.si" };

        var full = renderer.RenderAsync(compiled, SignatureKind.New, Ana, Org).AsTask().Result;
        var sparse = renderer.RenderAsync(compiled, SignatureKind.New, spela, org).AsTask().Result;

        Assert.Contains("Ana Novak", full.Html);
        Assert.Contains("T: <a href=\"tel:&#x2B;38623005000\">&#x2B;386 2 300 50 00</a>", full.Html); // Fluid kodira + kot HTML entiteto
        Assert.Contains("Špela Žužek", sparse.Html);
        Assert.Contains("Drugo d.o.o.", sparse.Html);
        Assert.DoesNotContain("T: ", sparse.Html);
        Assert.DoesNotContain("M: ", sparse.Html);
        Assert.Contains("T: +386 2 300 50 00", full.Text);
        Assert.DoesNotContain("T:", sparse.Text);
        Assert.DoesNotContain("{%", sparse.Text);
        Assert.DoesNotContain("\n\n\n", sparse.Text);
    }

    [Fact]
    public void Fields_not_found_in_the_pasted_signature_are_reported()
    {
        var result = SignatureImporter.Convert(OutlookSignature, Ana, Org);

        Assert.Contains(result.Notes, n => n is { Code: "notFound", Detail: "user.department" });
        // "Ana" in "Novak" sta del imena, ki je bilo najdeno.
        Assert.DoesNotContain(result.Notes, n => n is { Code: "notFound", Detail: "user.givenName" });
    }

    [Fact]
    public void Dangerous_content_in_the_pasted_signature_is_removed_and_reported()
    {
        var result = SignatureImporter.Convert("<p onclick=\"x()\">Ana Novak<script>alert(1)</script></p>", Ana, Org);

        Assert.DoesNotContain("script", result.Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", result.Html);
        Assert.Contains(result.Notes, n => n is { Code: "removed.dangerous", Detail: "<script>" });
    }

    [Fact]
    public void CodeTwo_placeholders_and_remove_if_empty_tags_are_converted()
    {
        const string input = "<p>{First name} {Last name}</p><p>{RT}Phone: {Phone}{/RT}</p><p>{RT}<b>Mobile:</b> {Mobile as link}<br>{/RT}</p><p>{Fax} {Email as link}</p>";

        var result = SignatureImporter.Convert(input);

        Assert.Contains("<p>{{ user.givenName }} {{ user.surname }}</p>", result.Html);
        Assert.Contains("{% if user.businessPhone %}Phone: {{ user.businessPhone }}{% endif %}", result.Html);
        Assert.Contains("{% if user.mobilePhone %}<b>Mobile:</b> <a href=\"tel:{{ user.mobilePhone | replace: ' ', '' }}\">{{ user.mobilePhone }}</a><br>{% endif %}", result.Html);
        Assert.Contains("<a href=\"mailto:{{ user.mail }}\">{{ user.mail }}</a>", result.Html);
        Assert.Contains("{{ user.fax }}", result.Html);
        Assert.DoesNotContain("{RT}", result.Html);
        Assert.DoesNotContain("{/RT}", result.Html);
    }

    [Theory]
    [InlineData("%DisplayName%", "{{ user.displayName }}")]
    [InlineData("##Job Title##", "{{ user.jobTitle }}")]
    [InlineData("&lt;&lt;Mobile Phone&gt;&gt;", "{{ user.mobilePhone }}")]
    [InlineData("[[Department]]", "{{ user.department }}")]
    [InlineData("{extensionAttribute3}", "{{ user.ext.ext3 }}")]
    public void Common_placeholder_styles_are_recognized(string placeholder, string expected)
    {
        var result = SignatureImporter.Convert($"<td>{placeholder}</td>");

        Assert.Contains(expected, result.Html);
    }

    [Fact]
    public void Existing_liquid_is_left_alone_and_a_signature_without_variables_is_flagged()
    {
        var withLiquid = SignatureImporter.Convert("<td>{{ user.displayName }} · {{ org.name }}</td>");
        Assert.Contains("{{ user.displayName }} · {{ org.name }}", withLiquid.Html);

        var plain = SignatureImporter.Convert("<td>Jana Horvat, Direktor</td>");
        Assert.Contains(plain.Notes, n => n.Code == "noVariables");
    }

    [Fact]
    public void Signature365_double_brace_tokens_become_variables()
    {
        var result = SignatureImporter.Convert("<p><b>{{DisplayName}}</b><br>{{Title}}<br>{{StreetAddress}}, {{PostalCode}} {{City}}<br>{{Country}}<br>{{CustomAttribute3}}<br>{{Unknown}}</p>");

        Assert.Contains("{{ user.displayName }}", result.Html);
        Assert.Contains("{{ user.jobTitle }}", result.Html);
        Assert.Contains("{{ user.streetAddress }}", result.Html);
        Assert.Contains("{{ user.postalCode }} {{ user.city }}", result.Html);
        Assert.Contains("{{ user.country }}", result.Html);
        Assert.Contains("{{ user.ext.ext3 }}", result.Html);
        Assert.Contains("{{Unknown}}", result.Html);
        Assert.Contains(result.Notes, n => n.Code == "unrecognized" && n.Detail == "{{Unknown}}");
    }

    [Fact]
    public void Exchange_transport_rule_tokens_become_variables()
    {
        var result = SignatureImporter.Convert("<p>%%DisplayName%%<br>%%WindowsEmailAddress%%<br>%%StateOrProvince%%<br>%%Fax%%</p>");

        Assert.Contains("{{ user.displayName }}", result.Html);
        Assert.Contains("{{ user.mail }}", result.Html);
        Assert.Contains("{{ user.state }}", result.Html);
        Assert.Contains("{{ user.fax }}", result.Html);
        Assert.DoesNotContain("%%", result.Html);
    }

    [Fact]
    public void Existing_liquid_variables_are_left_alone()
    {
        var result = SignatureImporter.Convert("<p>{{ user.displayName }} {{ org.name }}</p>");

        Assert.Contains("{{ user.displayName }} {{ org.name }}", result.Html);
        Assert.DoesNotContain(result.Notes, n => n.Code == "unrecognized");
    }

    [Fact]
    public void Address_fields_render()
    {
        var renderer = new LiquidSignatureRenderer();
        var user = Ana with { StreetAddress = "Obrežna ulica 170", PostalCode = "2000", City = "Maribor", Country = "Slovenija", Fax = "+386 2 300 50 99" };
        var compiled = renderer.Compile(new SignatureTemplateSource { Id = "t", NewHtml = "{{ user.streetAddress }}, {{ user.postalCode }} {{ user.city }}, {{ user.country }}", NewText = "F {{ user.fax }}" });
        var signature = renderer.RenderAsync(compiled, SignatureKind.New, user, null).AsTask().Result;

        Assert.Contains("Obrežna ulica 170, 2000 Maribor, Slovenija", signature.Html);
        Assert.Contains("F +386 2 300 50 99", signature.Text);
    }
}
