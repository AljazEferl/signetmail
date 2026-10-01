using SignetMail.Core.Assignment;
using SignetMail.Core.Campaigns;
using SignetMail.Core.Models;

namespace SignetMail.Core.Tests;

public sealed class CampaignTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly UserProfile Sales = new() { Id = "1", UserPrincipalName = "ana@primer.si", DisplayName = "Ana", Department = "Prodaja" };

    private static CampaignDefinition Campaign(string name, TemplateRule? audience = null, bool replies = false) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        BannerUrl = "https://primer.si/b.png",
        TargetUrl = "https://primer.si/",
        AltText = name,
        UtmCampaign = name,
        IncludeInReplies = replies,
        Audience = audience ?? new TemplateRule(),
    };

    [Fact]
    public void First_matching_active_campaign_wins_and_users_outside_the_audience_get_none()
    {
        var hr = Campaign("kadri", new TemplateRule { Department = "Kadri" });
        var sales = Campaign("prodaja", new TemplateRule { Department = "Prodaja" });
        var everyone = Campaign("vsi");

        Assert.Equal("prodaja", CampaignSelector.Select(Sales, [hr, sales, everyone], SignatureKind.New, Now)!.Name);
        Assert.Equal("vsi", CampaignSelector.Select(Sales with { Department = "IT" }, [hr, sales, everyone], SignatureKind.New, Now)!.Name);
        Assert.Null(CampaignSelector.Select(Sales with { Department = "IT" }, [hr, sales], SignatureKind.New, Now));
    }

    [Fact]
    public void Window_is_respected_and_replies_only_get_the_banner_when_the_campaign_asks_for_it()
    {
        var future = Campaign("kmalu", new TemplateRule { StartsUtc = Now.AddDays(1) });
        var past = Campaign("mimo", new TemplateRule { EndsUtc = Now });
        Assert.Null(CampaignSelector.Select(Sales, [future, past], SignatureKind.New, Now));

        var plain = Campaign("samo-novi");
        var withReplies = Campaign("tudi-odgovori", replies: true);
        Assert.Null(CampaignSelector.Select(Sales, [plain], SignatureKind.Reply, Now));
        Assert.Equal("tudi-odgovori", CampaignSelector.Select(Sales, [plain, withReplies], SignatureKind.Reply, Now)!.Name);
    }

    [Fact]
    public void Banner_values_are_encoded_and_added_to_both_versions()
    {
        var (html, text) = CampaignBanner.Append("<p>Ana</p>", "Ana", "https://h/c/1?a=\"x\"", "https://h/i.png", "Akcija <b>\"-20%\"");

        Assert.StartsWith("<p>Ana</p><table", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&quot;", html);
        Assert.Equal("Ana\n\nAkcija <b>\"-20%\": https://h/c/1?a=\"x\"", text);
    }

    [Fact]
    public void Utm_tags_are_added_without_overwriting_the_ones_marketing_set()
    {
        Assert.Equal(
            "https://shop.si/a?x=1&utm_source=email-signature&utm_medium=email&utm_campaign=jesen",
            CampaignLinks.WithUtm("https://shop.si/a?x=1", "jesen"));
        Assert.Equal(
            "https://shop.si/a?utm_source=moj&utm_medium=email&utm_campaign=jesen",
            CampaignLinks.WithUtm("https://shop.si/a?utm_source=moj", "jesen"));
    }

    [Theory]
    [InlineData("https://primer.si/x", true)]
    [InlineData("http://localhost:8443/uploads/a.png", true)]
    [InlineData("http://primer.si/x", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:image/png;base64,AAAA", false)]
    [InlineData("https://user:pass@primer.si/", false)]
    [InlineData("/relativno", false)]
    [InlineData("", false)]
    public void Only_full_https_addresses_are_accepted(string url, bool expected) =>
        Assert.Equal(expected, CampaignLinks.IsAcceptableUrl(url));

    [Fact]
    public void Slug_drops_diacritics_and_punctuation() =>
        Assert.Equal("jesenska-akcija-cevlji-vec", CampaignLinks.Slugify("Jesenska akcija – Čevlji & Več!"));

    [Theory]
    [InlineData("GET", "Mozilla/5.0 (Windows NT 10.0) Chrome/120.0 Safari/537.36", false)]
    [InlineData("GET", "Mozilla/5.0 (iPhone) AppleWebKit Mobile Safari", false)]
    [InlineData("GET", "Mozilla/5.0 BingPreview/1.0b", true)]
    [InlineData("GET", "Mozilla/5.0 (compatible; Googlebot/2.1)", true)]
    [InlineData("GET", "python-requests/2.31", true)]
    [InlineData("GET", "", true)]
    [InlineData("GET", null, true)]
    [InlineData("HEAD", "Mozilla/5.0 Chrome/120", true)]
    public void Automated_requests_are_told_apart_from_people(string method, string? userAgent, bool automated) =>
        Assert.Equal(automated, ClickFilter.IsAutomated(method, userAgent));
}
