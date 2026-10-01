using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SignetMail.Core.Html;

public abstract class HtmlNode;

/// <summary>Besedilo v dekodirani obliki (entitete so razrešene); pri izpisu se znova kodira.</summary>
public sealed class HtmlText(string value) : HtmlNode
{
    public string Value { get; set; } = value;
}

public sealed class HtmlElement(string name) : HtmlNode
{
    /// <summary>Ime v malih črkah. Ime "#if" je umetna ovojnica za Liquid <c>{% if %}</c> (nastane pri uvozu).</summary>
    public string Name { get; } = name;

    public List<KeyValuePair<string, string>> Attributes { get; } = [];
    public List<HtmlNode> Children { get; } = [];

    /// <summary>Za "#if": pogoj, npr. "user.mobilePhone".</summary>
    public string? Condition { get; init; }

    public string? GetAttribute(string attribute) =>
        Attributes.FirstOrDefault(a => a.Key == attribute) is { Key: not null } found ? found.Value : null;

    public bool HasAttribute(string attribute) => Attributes.Any(a => a.Key == attribute);

    public void SetAttribute(string attribute, string value)
    {
        var index = Attributes.FindIndex(a => a.Key == attribute);
        if (index >= 0) Attributes[index] = new(attribute, value);
        else Attributes.Add(new(attribute, value));
    }
}

/// <summary>
/// Preprost, odporen razčlenjevalnik HTML za podpise: ne izvaja ničesar, ne zahteva veljavnega HTML
/// (Outlook/Word ga proizvaja neveljavnega) in nikoli ne vrže zaradi vsebine. Liquid ({{ }} in {% %})
/// ščiti <see cref="SignatureHtmlSanitizer"/> pred razčlenjevanjem.
/// </summary>
public static class HtmlParser
{
    public const int MaxLength = 262_144;
    public const int MaxDepth = 64;
    private const int MaxAttributes = 50;

    private static readonly HashSet<string> VoidElements =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"];

    private static readonly HashSet<string> RawTextElements = ["script", "style", "textarea", "title", "xmp", "noscript"];
    private static readonly HashSet<string> ClosesParagraph = ["p", "div", "table", "ul", "ol", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "blockquote", "pre"];
    private static readonly HashSet<string> TableSections = ["tbody", "thead", "tfoot"];

    public static List<HtmlNode> Parse(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        var root = new HtmlElement("#root");
        var stack = new List<HtmlElement> { root };
        var i = 0;

        while (i < html.Length)
        {
            if (html[i] == '<' && i + 1 < html.Length)
            {
                if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
                {
                    var end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    i = end < 0 ? html.Length : end + 3;
                    continue;
                }

                if (html[i + 1] is '!' or '?')
                {
                    var end = html.IndexOf('>', i);
                    i = end < 0 ? html.Length : end + 1;
                    continue;
                }

                if (html[i + 1] == '/' && i + 2 < html.Length && char.IsAsciiLetter(html[i + 2]))
                {
                    var j = i + 2;
                    var start = j;
                    while (j < html.Length && IsNameChar(html[j])) j++;
                    var name = html[start..j].ToLowerInvariant();
                    var end = html.IndexOf('>', j);
                    i = end < 0 ? html.Length : end + 1;
                    Close(stack, name);
                    continue;
                }

                if (char.IsAsciiLetter(html[i + 1]) && TryParseStartTag(html, ref i, out var element, out var selfClosing))
                {
                    Open(stack, element, selfClosing);
                    if (RawTextElements.Contains(element.Name) && !selfClosing)
                    {
                        var close = html.IndexOf("</" + element.Name, i, StringComparison.OrdinalIgnoreCase);
                        var raw = close < 0 ? html[i..] : html[i..close];
                        if (raw.Length > 0) element.Children.Add(new HtmlText(raw));
                        var after = close < 0 ? -1 : html.IndexOf('>', close);
                        i = after < 0 ? html.Length : after + 1;
                        Close(stack, element.Name);
                    }

                    continue;
                }
            }

            // Besedilo do naslednjega "<" (samotni "<" je navadno besedilo).
            var next = html.IndexOf('<', i + 1);
            if (next < 0) next = html.Length;
            AppendText(stack[^1], WebUtility.HtmlDecode(html[i..next]));
            i = next;
        }

        return root.Children;
    }

    private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-';

    private static void AppendText(HtmlElement parent, string text)
    {
        if (text.Length == 0) return;
        if (parent.Children.Count > 0 && parent.Children[^1] is HtmlText last)
        {
            last.Value += text;
            return;
        }

        parent.Children.Add(new HtmlText(text));
    }

    private static bool TryParseStartTag(string s, ref int pos, out HtmlElement element, out bool selfClosing)
    {
        var i = pos + 1;
        var start = i;
        while (i < s.Length && IsNameChar(s[i])) i++;
        element = new HtmlElement(s[start..i].ToLowerInvariant());
        selfClosing = false;

        while (true)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i >= s.Length) return false;
            if (s[i] == '>')
            {
                i++;
                break;
            }

            if (s[i] == '/')
            {
                if (i + 1 < s.Length && s[i + 1] == '>')
                {
                    selfClosing = true;
                    i += 2;
                    break;
                }

                i++;
                continue;
            }

            var nameStart = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('=' or '>' or '/')) i++;
            if (i == nameStart)
            {
                i++;
                continue;
            }

            var attribute = s[nameStart..i].ToLowerInvariant();
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            var value = "";
            if (i < s.Length && s[i] == '=')
            {
                i++;
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i < s.Length && s[i] is '"' or '\'')
                {
                    var quote = s[i];
                    var valueStart = ++i;
                    var valueEnd = s.IndexOf(quote, valueStart);
                    if (valueEnd < 0) return false;
                    value = s[valueStart..valueEnd];
                    i = valueEnd + 1;
                }
                else
                {
                    var valueStart = i;
                    while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '>') i++;
                    value = s[valueStart..i];
                }
            }

            if (element.Attributes.Count < MaxAttributes && !element.HasAttribute(attribute))
            {
                element.Attributes.Add(new(attribute, WebUtility.HtmlDecode(value)));
            }
        }

        pos = i;
        return true;
    }

    private static void Open(List<HtmlElement> stack, HtmlElement element, bool selfClosing)
    {
        ImplicitClose(stack, element.Name);
        stack[^1].Children.Add(element);
        if (selfClosing || VoidElements.Contains(element.Name) || stack.Count >= MaxDepth)
        {
            return;
        }

        stack.Add(element);
    }

    private static void ImplicitClose(List<HtmlElement> stack, string opening)
    {
        switch (opening)
        {
            case "li":
                PopTo(stack, ["li"], ["ul", "ol"]);
                break;
            case "td" or "th":
                PopTo(stack, ["td", "th"], ["tr", "table"]);
                break;
            case "tr":
                PopTo(stack, ["tr"], ["table", "thead", "tbody", "tfoot"]);
                break;
            case var name when TableSections.Contains(name):
                PopTo(stack, ["tr", "td", "th", "tbody", "thead", "tfoot"], ["table"]);
                break;
            case var name when ClosesParagraph.Contains(name):
                if (stack.Count > 1 && stack[^1].Name == "p") stack.RemoveAt(stack.Count - 1);
                break;
        }
    }

    /// <summary>Zapre najbližji odprti element iz <paramref name="names"/>, če pred njim ni elementa iz <paramref name="boundaries"/>.</summary>
    private static void PopTo(List<HtmlElement> stack, string[] names, string[] boundaries)
    {
        for (var i = stack.Count - 1; i > 0; i--)
        {
            if (boundaries.Contains(stack[i].Name)) return;
            if (names.Contains(stack[i].Name))
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }

    private static void Close(List<HtmlElement> stack, string name)
    {
        for (var i = stack.Count - 1; i > 0; i--)
        {
            if (stack[i].Name == name)
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }
}

public static class HtmlWriter
{
    private static readonly HashSet<string> VoidElements = ["br", "hr", "img", "col"];

    public static string Write(IEnumerable<HtmlNode> nodes)
    {
        var builder = new StringBuilder();
        foreach (var node in nodes) Write(builder, node);
        return builder.ToString();
    }

    public static string EncodeText(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace(' '.ToString(), "&nbsp;", StringComparison.Ordinal);

    public static string EncodeAttribute(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static void Write(StringBuilder builder, HtmlNode node)
    {
        switch (node)
        {
            case HtmlText text:
                builder.Append(EncodeText(text.Value));
                break;
            case HtmlElement { Name: "#if" } wrapper:
                builder.Append("{% if ").Append(wrapper.Condition).Append(" %}");
                foreach (var child in wrapper.Children) Write(builder, child);
                builder.Append("{% endif %}");
                break;
            case HtmlElement element:
                builder.Append('<').Append(element.Name);
                foreach (var (key, value) in element.Attributes)
                {
                    builder.Append(' ').Append(key).Append("=\"").Append(EncodeAttribute(value)).Append('"');
                }

                builder.Append('>');
                if (VoidElements.Contains(element.Name)) break;
                foreach (var child in element.Children) Write(builder, child);
                builder.Append("</").Append(element.Name).Append('>');
                break;
        }
    }
}
