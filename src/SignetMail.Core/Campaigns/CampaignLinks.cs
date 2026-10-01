using System.Web;

namespace SignetMail.Core.Campaigns;

public static class CampaignLinks
{
    public const string UtmSource = "email-signature";
    public const string UtmMedium = "email";

    /// <summary>
    /// Ciljni naslov z dodanimi UTM oznakami, da kliki v Google Analytics (ali podobnem) pridejo pod pravo kampanjo.
    /// Že obstoječe utm_* vrednosti, ki jih je marketing nastavil sam, ostanejo nespremenjene.
    /// </summary>
    public static string WithUtm(string targetUrl, string utmCampaign)
    {
        var builder = new UriBuilder(targetUrl);
        var query = HttpUtility.ParseQueryString(builder.Query);
        Set(query, "utm_source", UtmSource);
        Set(query, "utm_medium", UtmMedium);
        Set(query, "utm_campaign", utmCampaign);
        builder.Query = query.ToString();
        return builder.Uri.AbsoluteUri;

        static void Set(System.Collections.Specialized.NameValueCollection q, string key, string value)
        {
            if (string.IsNullOrEmpty(q[key]))
            {
                q[key] = value;
            }
        }
    }

    /// <summary>Ali je naslov dovoljen za sliko ali cilj kampanje: https, ali http samo za lokalni razvoj.</summary>
    public static bool IsAcceptableUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2000 || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttps
               || (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host == "localhost"));
    }

    /// <summary>Ime kampanje → oznaka za utm_campaign (male črke, številke, - in _).</summary>
    public static string Slugify(string name)
    {
        var chars = name.Trim().ToLowerInvariant()
            .Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')
            .ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length > 64 ? slug[..64].TrimEnd('-') : slug;
    }
}
