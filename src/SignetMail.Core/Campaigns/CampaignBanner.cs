using System.Text.Encodings.Web;

namespace SignetMail.Core.Campaigns;

/// <summary>
/// Pasica kampanje v podpisu: slika s povezavo prek sledilnega naslova (/c/&lt;id&gt;) in besedilna različica.
/// Vse vrednosti so kodirane, da kampanja z napačnim vnosom ne more pokvariti podpisa.
/// </summary>
public static class CampaignBanner
{
    public static (string Html, string Text) Build(string trackingUrl, string bannerUrl, string altText)
    {
        var encoder = HtmlEncoder.Default;
        var html =
            "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin-top:12px\"><tr><td>" +
            $"<a href=\"{encoder.Encode(trackingUrl)}\" target=\"_blank\" rel=\"noopener\">" +
            $"<img src=\"{encoder.Encode(bannerUrl)}\" alt=\"{encoder.Encode(altText)}\" " +
            "style=\"display:block;border:0;max-width:600px;height:auto\"></a></td></tr></table>";
        var text = $"{altText.Trim()}: {trackingUrl}";
        return (html, text);
    }

    /// <summary>Doda blok pasice na konec podpisa (HTML in besedilo).</summary>
    public static (string Html, string Text) Append(string html, string text, string trackingUrl, string bannerUrl, string altText)
    {
        var banner = Build(trackingUrl, bannerUrl, altText);
        return (html + banner.Html, string.IsNullOrWhiteSpace(text) ? banner.Text : text + "\n\n" + banner.Text);
    }
}
