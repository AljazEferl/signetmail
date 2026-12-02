using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

public class PhoneFormatterTests
{
    [Theory]
    // Domači zapis iz imenika → mednarodni.
    [InlineData("040 333 444", "SI", "+386 40 333 444")]
    [InlineData("040333444", "SI", "+386 40 333 444")]
    [InlineData("(040) 333-444", "SI", "+386 40 333 444")]
    [InlineData("00386 40 333 444", "SI", "+386 40 333 444")]
    [InlineData("+386 40 333 444", "SI", "+386 40 333 444")]
    // Druge države z isto predlogo.
    [InlineData("0664 1234567", "AT", "+43 664 1234567")]
    [InlineData("0151 23456789", "DE", "+49 1512 3456789")]
    [InlineData("020 7946 0100", "GB", "+44 20 7946 0100")]
    public void International_format_unifies_mixed_directory_values(string raw, string region, string expected) =>
        Assert.Equal(expected, PhoneFormatter.Format(raw, PhoneNumberStyle.International, region));

    [Theory]
    [InlineData("+386 40 333 444", "SI", "040 333 444")]
    [InlineData("+386 1 555 01 00", "SI", "01 555 01 00")]
    [InlineData("040 333 444", "SI", "040 333 444")]
    public void National_format_turns_international_values_back(string raw, string region, string expected) =>
        Assert.Equal(expected, PhoneFormatter.Format(raw, PhoneNumberStyle.National, region));

    [Fact]
    public void Parentheses_are_kept_only_where_they_are_the_local_convention()
    {
        // ZDA jih pišejo, Slovenija ne.
        Assert.Equal("(202) 555-0114", PhoneFormatter.Format("202 555 0114", PhoneNumberStyle.National, "US"));
        Assert.Equal("01 555 01 00", PhoneFormatter.Format("+386 1 555 01 00", PhoneNumberStyle.National, "SI"));
    }

    [Fact]
    public void E164_has_no_spaces_so_it_can_be_used_in_a_tel_link() =>
        Assert.Equal("+38640333444", PhoneFormatter.Format("040 333 444", PhoneNumberStyle.E164, "SI"));

    [Theory]
    // Besedilo namesto številke, prekratka številka, neobstoječa omrežna skupina: pustimo, kot je.
    [InlineData("pokličite me", "SI")]
    [InlineData("int. 125", "SI")]
    [InlineData("123", "SI")]
    [InlineData("040 333 444", null)]        // brez države in brez + ni kaj razbrati
    [InlineData("040 333 444", "XX")]        // neobstoječa oznaka države
    public void Unparsable_values_are_returned_unchanged(string raw, string? region) =>
        Assert.Equal(raw, PhoneFormatter.Format(raw, PhoneNumberStyle.International, region));

    [Fact]
    public void A_plus_number_needs_no_region() =>
        Assert.Equal("+386 40 333 444", PhoneFormatter.Format("+38640333444", PhoneNumberStyle.International, null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_stays_empty(string? raw) =>
        Assert.Equal("", PhoneFormatter.Format(raw, PhoneNumberStyle.International, "SI"));

    [Fact]
    public async Task Template_filter_uses_the_region_from_the_organization()
    {
        var renderer = new LiquidSignatureRenderer();
        var template = renderer.Compile(new SignatureTemplateSource
        {
            Id = "test",
            NewHtml = "<p>{{ user.mobilePhone | phone }} / {{ user.businessPhone | phone: \"national\" }}</p>",
            NewText = "{{ user.mobilePhone | phone: \"e164\" }}",
        });

        var user = new UserProfile
        {
            Id = "1",
            UserPrincipalName = "ana.novak@primer.si",
            DisplayName = "Ana Novak",
            MobilePhone = "040 333 444",
            BusinessPhone = "+386 1 555 01 00",
        };

        var rendered = await renderer.RenderAsync(template, SignatureKind.New, user,
            new Dictionary<string, string> { [PhoneFormatter.RegionField] = "SI" });

        // Kodirnik HTML zapiše + kot &#x2B; (zgodovinski napadi prek UTF-7); odjemalci to prikažejo pravilno.
        var html = System.Net.WebUtility.HtmlDecode(rendered.Html);
        Assert.Contains("+386 40 333 444", html, StringComparison.Ordinal);
        Assert.Contains("01 555 01 00", html, StringComparison.Ordinal);
        Assert.Equal("+38640333444", rendered.Text);
    }

    [Fact]
    public async Task Without_a_region_the_number_is_left_as_the_directory_has_it()
    {
        var renderer = new LiquidSignatureRenderer();
        var template = renderer.Compile(new SignatureTemplateSource
        {
            Id = "test",
            NewHtml = "<p>{{ user.mobilePhone | phone }}</p>",
            NewText = "{{ user.mobilePhone | phone }}",
        });

        var user = new UserProfile
        {
            Id = "1",
            UserPrincipalName = "ana.novak@primer.si",
            DisplayName = "Ana Novak",
            MobilePhone = "040 333 444",
        };

        var rendered = await renderer.RenderAsync(template, SignatureKind.New, user);

        Assert.Equal("040 333 444", rendered.Text);
    }

    [Fact]
    public async Task The_second_argument_overrides_the_organization_region()
    {
        var renderer = new LiquidSignatureRenderer();
        var template = renderer.Compile(new SignatureTemplateSource
        {
            Id = "test",
            NewHtml = "<p>x</p>",
            NewText = "{{ user.mobilePhone | phone: \"international\", \"AT\" }}",
        });

        var user = new UserProfile
        {
            Id = "1",
            UserPrincipalName = "hans.gruber@primer.at",
            DisplayName = "Hans Gruber",
            MobilePhone = "0664 1234567",
        };

        var rendered = await renderer.RenderAsync(template, SignatureKind.New, user,
            new Dictionary<string, string> { [PhoneFormatter.RegionField] = "SI" });

        Assert.Equal("+43 664 1234567", rendered.Text);
    }

    [Fact]
    public async Task An_empty_phone_stays_falsy_so_the_line_can_be_hidden()
    {
        var renderer = new LiquidSignatureRenderer();
        var template = renderer.Compile(new SignatureTemplateSource
        {
            Id = "test",
            NewHtml = "<p>x</p>",
            NewText = "{% assign m = user.mobilePhone | phone %}{% if m %}M: {{ m }}{% endif %}ok",
        });

        var user = new UserProfile
        {
            Id = "1",
            UserPrincipalName = "ana.novak@primer.si",
            DisplayName = "Ana Novak",
            MobilePhone = "   ",
        };

        var rendered = await renderer.RenderAsync(template, SignatureKind.New, user,
            new Dictionary<string, string> { [PhoneFormatter.RegionField] = "SI" });

        Assert.Equal("ok", rendered.Text);
    }
}
