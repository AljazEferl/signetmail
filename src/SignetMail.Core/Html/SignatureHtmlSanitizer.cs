using System.Text.RegularExpressions;

namespace SignetMail.Core.Html;

/// <summary>Rezultat čiščenja: očiščeno drevo ter kaj je bilo odstranjeno (nevarno ali samo neprimerno za podpise).</summary>
public sealed class SanitizedDocument
{
    private readonly List<string> _liquid;

    internal SanitizedDocument(List<HtmlNode> nodes, List<string> liquid, IReadOnlyList<string> dangerous, IReadOnlyList<string> warnings)
    {
        Nodes = nodes;
        _liquid = liquid;
        Dangerous = dangerous;
        Warnings = warnings;
    }

    public List<HtmlNode> Nodes { get; }

    /// <summary>Odstranjeno, ker bi lahko škodovalo (skripte, obdelovalci dogodkov, javascript: povezave …).</summary>
    public IReadOnlyList<string> Dangerous { get; }

    /// <summary>Odstranjeno ali spremenjeno, ker v e-poštnih podpisih ne deluje (style bloki, razredi, slike v data: …).</summary>
    public IReadOnlyList<string> Warnings { get; }

    public string ToHtml() => SignatureHtmlSanitizer.RestoreLiquid(HtmlWriter.Write(Nodes), _liquid);

    /// <summary>Vrne Liquid, ki ga je razčlenjevalnik začasno nadomestil (za obdelavo besedila v drevesu).</summary>
    public string Restore(string text) => SignatureHtmlSanitizer.RestoreLiquid(text, _liquid);
}

/// <summary>
/// Čiščenje HTML podpisa po principu dovoljenega seznama: izpiše se samo to, kar je na seznamu, ostalo se zavrže.
/// Uporablja se pri uvozu in pri shranjevanju osnutkov, da urednik ne more vnesti skript, dogodkov in podobnega.
/// Liquid ({{ }} in {% %}) se pred razčlenjevanjem zaščiti in ostane nespremenjen.
/// </summary>
public static partial class SignatureHtmlSanitizer
{
    private static readonly HashSet<string> Allowed =
    [
        "a", "b", "strong", "i", "em", "u", "s", "strike", "br", "hr", "p", "div", "span", "table", "thead", "tbody", "tfoot",
        "tr", "td", "th", "colgroup", "col", "caption", "img", "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6", "font",
        "center", "small", "big", "sub", "sup", "blockquote", "pre", "code",
    ];

    // Odstranimo skupaj z vsebino; "Dangerous" so tisti, ki lahko izvajajo kodo ali pošiljajo podatke.
    private static readonly HashSet<string> DangerousElements =
    [
        "script", "iframe", "frame", "frameset", "object", "embed", "applet", "form", "input", "button", "textarea", "select",
        "option", "link", "meta", "base", "svg", "math", "template", "audio", "video", "source", "track", "canvas", "dialog",
    ];

    private static readonly HashSet<string> HarmlessDropped = ["style", "title", "head", "noscript", "xml"];

    private static readonly HashSet<string> Unwrapped = ["html", "body"];

    private static readonly HashSet<string> SafeAttributes =
    [
        "title", "dir", "align", "valign", "width", "height", "bgcolor", "color", "border", "cellpadding", "cellspacing",
        "colspan", "rowspan", "nowrap", "face", "size",
    ];

    [GeneratedRegex(@"\{\{.*?\}\}|\{%.*?%\}", RegexOptions.Singleline, matchTimeoutMilliseconds: 2000)]
    private static partial Regex LiquidSpan();

    [GeneratedRegex("(\\d+)")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"^[a-zA-Z0-9%.\-\s#(),\d]{0,60}$")]
    private static partial Regex SimpleValue();

    [GeneratedRegex(@"^([a-zA-Z][a-zA-Z0-9+.\-]*):")]
    private static partial Regex Scheme();

    [GeneratedRegex(@"^(color|background|background-color|font|font-[a-z]+|text-(align|decoration|transform|indent)|line-height|letter-spacing|white-space|vertical-align|width|height|min-width|max-width|min-height|max-height|margin|margin-[a-z]+|padding|padding-[a-z]+|border|border-[a-z\-]+|border-collapse|border-spacing|display|list-style|list-style-type|word-break|word-wrap|overflow-wrap)$")]
    private static partial Regex StyleProperty();

    [GeneratedRegex(@"^[a-zA-Z0-9#(),.%\s\-'""/!+:]*$")]
    private static partial Regex StyleValue();

    public static SanitizedDocument Run(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (html.Length > HtmlParser.MaxLength)
        {
            throw new ArgumentException($"HTML podpisa je predolg (največ {HtmlParser.MaxLength / 1024} KB).", nameof(html));
        }

        var liquid = new List<string>();
        var protectedHtml = LiquidSpan().Replace(html.Replace("", "").Replace("", ""), match =>
        {
            liquid.Add(match.Value);
            return $"{liquid.Count - 1}";
        });

        var dangerous = new HashSet<string>(StringComparer.Ordinal);
        var warnings = new HashSet<string>(StringComparer.Ordinal);
        var nodes = Clean(HtmlParser.Parse(protectedHtml), dangerous, warnings);
        return new SanitizedDocument(nodes, liquid, dangerous.ToList(), warnings.ToList());
    }

    public static (string Html, IReadOnlyList<string> Dangerous, IReadOnlyList<string> Warnings) Sanitize(string html)
    {
        var document = Run(html);
        return (document.ToHtml(), document.Dangerous, document.Warnings);
    }

    internal static string RestoreLiquid(string text, List<string> liquid) =>
        Placeholder().Replace(text, m => int.TryParse(m.Groups[1].Value, out var index) && index < liquid.Count ? liquid[index] : "");

    private static List<HtmlNode> Clean(IEnumerable<HtmlNode> nodes, HashSet<string> dangerous, HashSet<string> warnings)
    {
        var result = new List<HtmlNode>();
        foreach (var node in nodes)
        {
            switch (node)
            {
                case HtmlText text:
                    result.Add(text);
                    break;
                case HtmlElement element:
                    CleanElement(element, result, dangerous, warnings);
                    break;
            }
        }

        return result;
    }

    private static void CleanElement(HtmlElement element, List<HtmlNode> output, HashSet<string> dangerous, HashSet<string> warnings)
    {
        var name = element.Name;
        if (DangerousElements.Contains(name))
        {
            dangerous.Add($"<{name}>");
            return;
        }

        if (HarmlessDropped.Contains(name))
        {
            warnings.Add(name == "style" ? "<style> block removed (use inline styles)" : $"<{name}> removed");
            return;
        }

        if (Unwrapped.Contains(name) || !Allowed.Contains(name))
        {
            if (!Unwrapped.Contains(name) && !name.StartsWith('#'))
            {
                warnings.Add($"<{name}> tag removed (content kept)");
            }

            output.AddRange(Clean(element.Children, dangerous, warnings));
            return;
        }

        var clean = new HtmlElement(name);
        foreach (var (attribute, value) in element.Attributes)
        {
            if (FilterAttribute(name, attribute, value, dangerous, warnings) is { } filtered)
            {
                clean.Attributes.Add(new(attribute, filtered));
            }
        }

        clean.Children.AddRange(Clean(element.Children, dangerous, warnings));
        output.Add(clean);
    }

    private static string? FilterAttribute(string element, string attribute, string value, HashSet<string> dangerous, HashSet<string> warnings)
    {
        if (attribute.StartsWith("on", StringComparison.Ordinal))
        {
            dangerous.Add($"event handler ({attribute})");
            return null;
        }

        if (value.Length > 2000) return null;

        switch (attribute)
        {
            case "style":
                return FilterStyle(value, dangerous, warnings) is { Length: > 0 } style ? style : null;
            case "href" when element == "a":
                return FilterUrl(value, isImage: false, dangerous, warnings);
            case "src" when element == "img":
                return FilterUrl(value, isImage: true, dangerous, warnings);
            case "alt" when element == "img":
                return value.Length <= 300 ? value : value[..300];
            case "role":
                return value == "presentation" ? value : null;
            case "title":
                return value.Length <= 300 ? value : value[..300];
            default:
                return SafeAttributes.Contains(attribute) && SimpleValue().IsMatch(value) ? value : null;
        }
    }

    private static string? FilterUrl(string value, bool isImage, HashSet<string> dangerous, HashSet<string> warnings)
    {
        // Brskalniki pri shemi ignorirajo presledke in krmilne znake ("java\tscript:").
        var compact = new string(value.Where(c => c > ' ').ToArray());
        if (compact.Length == 0) return null;
        if (compact[0] == '') return value; // Liquid, npr. {{ org.logoUrl }}: vrednost določi organizacija

        var match = Scheme().Match(compact);
        if (!match.Success)
        {
            if (compact.StartsWith('#')) return value;
            warnings.Add($"relative link removed ({Truncate(compact)}); use a full https:// address");
            return null;
        }

        var scheme = match.Groups[1].Value.ToLowerInvariant();
        switch (scheme)
        {
            case "https" or "http":
                return value;
            case "mailto" or "tel" when !isImage:
                return value;
            case "data" when isImage && compact.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase):
                warnings.Add("embedded (data:) image removed; upload the logo and use its address");
                return null;
            case "cid":
                warnings.Add("embedded (cid:) image removed; use a hosted image");
                return null;
            default:
                dangerous.Add($"{scheme}: link");
                return null;
        }
    }

    private static string FilterStyle(string value, HashSet<string> dangerous, HashSet<string> warnings)
    {
        var kept = new List<string>();
        foreach (var declaration in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = declaration.IndexOf(':');
            if (colon <= 0) continue;
            var property = declaration[..colon].Trim().ToLowerInvariant();
            var propertyValue = declaration[(colon + 1)..].Trim();
            if (property.StartsWith("mso-", StringComparison.Ordinal) || property.StartsWith("-ms-", StringComparison.Ordinal)) continue;

            var lowered = propertyValue.ToLowerInvariant();
            if (lowered.Contains("expression", StringComparison.Ordinal) || lowered.Contains("javascript", StringComparison.Ordinal)
                || lowered.Contains("behavior", StringComparison.Ordinal) || lowered.Contains("binding", StringComparison.Ordinal)
                || lowered.Contains("@import", StringComparison.Ordinal) || lowered.Contains('\\'))
            {
                dangerous.Add($"style ({property})");
                continue;
            }

            if (lowered.Contains("url(", StringComparison.Ordinal))
            {
                warnings.Add("CSS url(...) removed (background images do not work in e-mail)");
                continue;
            }

            if (!StyleProperty().IsMatch(property) || !StyleValue().IsMatch(propertyValue)) continue;
            if (property == "display" && lowered is "none") continue;
            kept.Add($"{property}:{propertyValue}");
        }

        return string.Join(";", kept);
    }

    private static string Truncate(string value) => value.Length <= 40 ? value : value[..40] + "…";
}
