using System.Text.Json;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

/// <summary>
/// Predloge, ki jih ustvari oblikovalec v portalu (fikstura iz portalskega testa designerFixture.test.ts),
/// se morajo na strežniku prevesti in izrisati brez ostankov Liquida in brez praznih vrstic.
/// </summary>
public sealed class DesignerTemplateTests
{
    private static readonly UserProfile Ana = new()
    {
        Id = "1",
        UserPrincipalName = "ana.novak@acme.si",
        DisplayName = "Ana Novak",
        JobTitle = "Vodja prodaje",
        Mail = "ana.novak@acme.si",
        BusinessPhone = "+386 1 234 56 78",
    };

    private static readonly Dictionary<string, string> Org = new()
    {
        ["name"] = "Acme d.o.o.",
        ["website"] = "www.acme.si",
        ["websiteUrl"] = "https://www.acme.si",
        ["logoUrl"] = "https://cdn.example/logo.png",
        ["linkedinUrl"] = "https://linkedin.example/acme",
        ["disclaimer"] = "Prva vrstica\nDruga <vrstica>",
    };

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (var item in Load())
        {
            data.Add(item.GetProperty("name").GetString()!);
        }

        return data;
    }

    private static List<JsonElement> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "designer-templates.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.EnumerateArray().ToList();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Designed_template_renders_cleanly(string name)
    {
        var item = Load().Single(i => i.GetProperty("name").GetString() == name);
        var renderer = new LiquidSignatureRenderer();
        var compiled = renderer.Compile(new SignatureTemplateSource
        {
            Id = name,
            NewHtml = item.GetProperty("newHtml").GetString()!,
            NewText = item.GetProperty("newText").GetString()!,
            ReplyHtml = item.GetProperty("replyHtml").GetString(),
            ReplyText = item.GetProperty("replyText").GetString(),
        });

        var full = await renderer.RenderAsync(compiled, SignatureKind.New, Ana, Org);
        Assert.StartsWith("<table", full.Html);
        Assert.Contains("Ana Novak", full.Html);
        Assert.Contains("Acme d.o.o.", full.Html);
        Assert.Contains("#123456", full.Html);
        Assert.Contains("https://linkedin.example/acme", full.Html);
        Assert.Contains("Prva vrstica<br", full.Html);
        Assert.Contains("&lt;vrstica&gt;", full.Html);
        Assert.DoesNotContain("{{", full.Html);
        Assert.DoesNotContain("{%", full.Html);
        Assert.DoesNotContain("signetmail-design", full.Html);
        Assert.DoesNotContain(">M</span>", full.Html);
        Assert.DoesNotContain("\n\n", full.Text.Replace("\r\n", "\n"));
        Assert.StartsWith("Ana Novak\nVodja prodaje\nAcme d.o.o.", full.Text.Replace("\r\n", "\n"));

        var reply = await renderer.RenderAsync(compiled, SignatureKind.Reply, Ana, Org);
        Assert.Contains("Ana Novak", reply.Html);
        Assert.DoesNotContain("{{", reply.Html);
        Assert.DoesNotContain("\n\n", reply.Text.Replace("\r\n", "\n"));
    }
}
