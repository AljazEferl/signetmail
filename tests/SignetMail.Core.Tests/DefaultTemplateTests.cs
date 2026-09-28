using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

/// <summary>Preveri, da se prave predloge iz API projekta prevedejo in dajo smiseln rezultat.</summary>
public sealed class DefaultTemplateTests
{
    private static readonly string TemplateDir = Path.Combine(AppContext.BaseDirectory, "templates", "default");
    private static readonly string CompactDir = Path.Combine(AppContext.BaseDirectory, "templates", "compact");

    private static readonly Dictionary<string, string> Org = new()
    {
        ["name"] = "Primer d.o.o.",
        ["website"] = "www.primer.si",
        ["websiteUrl"] = "https://www.primer.si",
    };

    private static CompiledSignatureTemplate Load(LiquidSignatureRenderer renderer, string? directory = null)
    {
        var dir = directory ?? TemplateDir;
        return renderer.Compile(new SignatureTemplateSource
        {
            Id = Path.GetFileName(dir),
            NewHtml = File.ReadAllText(Path.Combine(dir, "new.html.liquid")),
            NewText = File.ReadAllText(Path.Combine(dir, "new.txt.liquid")),
            ReplyHtml = File.ReadAllText(Path.Combine(dir, "reply.html.liquid")),
            ReplyText = File.ReadAllText(Path.Combine(dir, "reply.txt.liquid")),
        });
    }

    private static readonly UserProfile Marko = new()
    {
        Id = "2",
        UserPrincipalName = "marko.kranjc@primer.si",
        DisplayName = "Marko Kranjc",
        JobTitle = "Inženir",
        Mail = "marko.kranjc@primer.si",
        BusinessPhone = "+386 2 300 50 10",
    };

    [Fact]
    public async Task New_signature_contains_user_and_company_but_no_empty_mobile_row()
    {
        var renderer = new LiquidSignatureRenderer();
        var result = await renderer.RenderAsync(Load(renderer), SignatureKind.New, Marko, Org);

        Assert.StartsWith("<table", result.Html);
        Assert.Contains("Marko Kranjc", result.Html);
        Assert.Contains("tel:+386230050", result.Html.Replace("&#x2B;", "+"));
        Assert.Contains("Primer d.o.o.", result.Html);
        Assert.DoesNotContain(">M</span>", result.Html);
    }

    [Fact]
    public async Task New_text_signature_has_no_blank_lines_for_missing_fields()
    {
        var renderer = new LiquidSignatureRenderer();
        var result = await renderer.RenderAsync(Load(renderer), SignatureKind.New, Marko, Org);

        Assert.Equal(
            "Marko Kranjc\nInženir\nT +386 2 300 50 10\nE marko.kranjc@primer.si\n\nPrimer d.o.o.\nwww.primer.si",
            result.Text.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task Reply_text_is_single_line()
    {
        var renderer = new LiquidSignatureRenderer();
        var result = await renderer.RenderAsync(Load(renderer), SignatureKind.Reply, Marko, Org);

        Assert.Equal("Marko Kranjc | Inženir | Primer d.o.o. | +386 2 300 50 10", result.Text);
    }

    [Fact]
    public async Task Compact_html_uses_literal_separators_and_organization_logo()
    {
        var renderer = new LiquidSignatureRenderer();
        var org = new Dictionary<string, string>(Org) { ["logoUrl"] = "https://cdn.primer.si/logo.png" };
        var user = Marko with { MobilePhone = "+386 41 000 000" };

        var result = await renderer.RenderAsync(Load(renderer, CompactDir), SignatureKind.New, user, org);

        Assert.Equal("compact", result.TemplateId);
        Assert.Contains("&nbsp;&nbsp;|&nbsp;&nbsp;", result.Html);
        Assert.DoesNotContain("&amp;nbsp;", result.Html);
        Assert.Contains("src=\"https://cdn.primer.si/logo.png\"", result.Html);
        Assert.Contains("Primer d.o.o.", result.Html);
    }

    [Fact]
    public async Task Compact_html_has_no_leading_separator_without_business_phone()
    {
        var renderer = new LiquidSignatureRenderer();
        var user = Marko with { BusinessPhone = null };

        var result = await renderer.RenderAsync(Load(renderer, CompactDir), SignatureKind.New, user, Org);

        var contacts = result.Html[result.Html.IndexOf("padding:4px 0 0 0", StringComparison.Ordinal)..];
        Assert.StartsWith("mailto:", contacts[(contacts.IndexOf("<a href=\"", StringComparison.Ordinal) + 9)..]);
    }

    [Fact]
    public async Task Compact_text_signature()
    {
        var renderer = new LiquidSignatureRenderer();
        var result = await renderer.RenderAsync(Load(renderer, CompactDir), SignatureKind.New, Marko, Org);

        Assert.Equal(
            "Marko Kranjc · Inženir\n+386 2 300 50 10 | marko.kranjc@primer.si\nPrimer d.o.o. · www.primer.si",
            result.Text.Replace("\r\n", "\n"));
    }
}
