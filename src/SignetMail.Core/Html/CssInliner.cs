using System.Text;
using System.Text.RegularExpressions;

namespace SignetMail.Core.Html;

/// <summary>
/// Prenese pravila iz blokov &lt;style&gt; v atribute <c>style</c> posameznih elementov, ker večina e-poštnih odjemalcev
/// (Outlook na spletu, mobilne aplikacije, Gmail) blokov &lt;style&gt; v podpisu ne upošteva.
/// </summary>
/// <remarks>
/// Podprti selektorji: element, .razred, #id, *, sestavljeni (a.gumb#x), potomec (a b) in otrok (a &gt; b).
/// Pravila s pseudo-razredi (:hover), atributnimi selektorji, @media in podobnim ostanejo v bloku &lt;style&gt;,
/// ker jih odjemalci, ki blok razumejo, še vedno uporabijo. Ostali del HTML (komentarji, MSO pogojni komentarji,
/// besedilo) se ne spremeni. Blok z <c>data-inline="false"</c> se ne obdela.
/// </remarks>
public static partial class CssInliner
{
    private static readonly HashSet<string> VoidElements =
        ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"];

    public static string Inline(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (html.IndexOf("<style", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return html;
        }

        var rules = new List<Rule>();
        var order = 0;
        var withoutStyles = StyleBlock().Replace(html, match =>
        {
            var attributes = match.Groups[1].Value;
            if (DataInlineFalse().IsMatch(attributes))
            {
                return match.Value;
            }

            var residual = new StringBuilder();
            foreach (var parsed in CssParser.Parse(match.Groups[2].Value, residual))
            {
                rules.Add(parsed with { Order = order++ });
            }

            var left = residual.ToString().Trim();
            return left.Length == 0 ? "" : $"<style{attributes}>\n{left}\n</style>";
        });

        return rules.Count == 0 ? withoutStyles : Apply(withoutStyles, rules);
    }

    [GeneratedRegex(@"<style\b([^>]*)>(.*?)</style\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StyleBlock();

    [GeneratedRegex(@"data-inline\s*=\s*[""']?false", RegexOptions.IgnoreCase)]
    private static partial Regex DataInlineFalse();

    // ------------------------------------------------------------------ prehod čez HTML

    private sealed record OpenElement(string Name, string? Id, HashSet<string> Classes);

    private static string Apply(string html, List<Rule> rules)
    {
        var output = new StringBuilder(html.Length + 256);
        var stack = new List<OpenElement>();
        var i = 0;

        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0)
            {
                output.Append(html, i, html.Length - i);
                break;
            }

            output.Append(html, i, lt - i);
            i = lt;

            if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
            {
                var end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                var stop = end < 0 ? html.Length : end + 3;
                output.Append(html, i, stop - i);
                i = stop;
                continue;
            }

            if (i + 1 < html.Length && html[i + 1] is '!' or '?')
            {
                var end = html.IndexOf('>', i);
                var stop = end < 0 ? html.Length : end + 1;
                output.Append(html, i, stop - i);
                i = stop;
                continue;
            }

            if (i + 2 < html.Length && html[i + 1] == '/' && char.IsAsciiLetter(html[i + 2]))
            {
                var end = html.IndexOf('>', i);
                var stop = end < 0 ? html.Length : end + 1;
                var name = ReadName(html, i + 2).ToLowerInvariant();
                var index = stack.FindLastIndex(e => e.Name == name);
                if (index >= 0) stack.RemoveRange(index, stack.Count - index);
                output.Append(html, i, stop - i);
                i = stop;
                continue;
            }

            if (i + 1 < html.Length && char.IsAsciiLetter(html[i + 1]) && TryReadTag(html, i, out var tag))
            {
                var element = Describe(tag);
                var rewritten = Rewrite(tag, element, stack, rules);
                output.Append(rewritten);
                i = tag.End;

                if (element.Name is "script" or "style" or "textarea" or "title")
                {
                    var close = html.IndexOf("</" + element.Name, i, StringComparison.OrdinalIgnoreCase);
                    var stop = close < 0 ? html.Length : close;
                    output.Append(html, i, stop - i);
                    i = stop;
                }
                else if (!tag.SelfClosing && !VoidElements.Contains(element.Name))
                {
                    stack.Add(element);
                }

                continue;
            }

            output.Append('<');
            i++;
        }

        return output.ToString();
    }

    private static string ReadName(string s, int start)
    {
        var end = start;
        while (end < s.Length && (char.IsAsciiLetterOrDigit(s[end]) || s[end] is ':' or '_' or '-')) end++;
        return s[start..end];
    }

    private sealed class Tag
    {
        public required string Text { get; init; }
        public required int End { get; init; }
        public required bool SelfClosing { get; init; }
        public required List<Attribute> Attributes { get; init; }
    }

    private sealed record Attribute(string Name, int ValueStart, int ValueEnd, bool Quoted);

    /// <summary>Prebere začetno oznako (z upoštevanjem narekovajev) in položaje atributov.</summary>
    private static bool TryReadTag(string html, int start, out Tag tag)
    {
        tag = null!;
        var i = start + 1;
        while (i < html.Length && (char.IsAsciiLetterOrDigit(html[i]) || html[i] is ':' or '_' or '-')) i++;
        var attributes = new List<Attribute>();

        while (true)
        {
            while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
            if (i >= html.Length) return false;
            if (html[i] == '>')
            {
                tag = new Tag { Text = html[start..(i + 1)], End = i + 1, SelfClosing = html[i - 1] == '/', Attributes = Relative(attributes, start) };
                return true;
            }

            if (html[i] == '/')
            {
                i++;
                continue;
            }

            var nameStart = i;
            while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('=' or '>' or '/')) i++;
            if (i == nameStart)
            {
                i++;
                continue;
            }

            var name = html[nameStart..i].ToLowerInvariant();
            while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
            if (i < html.Length && html[i] == '=')
            {
                i++;
                while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
                if (i < html.Length && html[i] is '"' or '\'')
                {
                    var quote = html[i];
                    var valueStart = i + 1;
                    var valueEnd = html.IndexOf(quote, valueStart);
                    if (valueEnd < 0) return false;
                    attributes.Add(new Attribute(name, valueStart, valueEnd, true));
                    i = valueEnd + 1;
                }
                else
                {
                    var valueStart = i;
                    while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] != '>') i++;
                    attributes.Add(new Attribute(name, valueStart, i, false));
                }
            }
            else
            {
                attributes.Add(new Attribute(name, i, i, false));
            }
        }
    }

    private static List<Attribute> Relative(List<Attribute> attributes, int offset) =>
        [.. attributes.Select(a => a with { ValueStart = a.ValueStart - offset, ValueEnd = a.ValueEnd - offset })];

    private static OpenElement Describe(Tag tag)
    {
        var name = ReadName(tag.Text, 1).ToLowerInvariant();
        string? id = null;
        var classes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attribute in tag.Attributes)
        {
            var value = tag.Text[attribute.ValueStart..attribute.ValueEnd];
            if (attribute.Name == "id") id = value.Trim();
            else if (attribute.Name == "class")
            {
                foreach (var c in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) classes.Add(c);
            }
        }

        return new OpenElement(name, id, classes);
    }

    private static string Rewrite(Tag tag, OpenElement element, List<OpenElement> ancestors, List<Rule> rules)
    {
        var matched = rules
            .Where(r => r.Selector.Matches(element, ancestors))
            .OrderBy(r => r.Selector.Specificity)
            .ThenBy(r => r.Order)
            .ToList();
        if (matched.Count == 0)
        {
            return tag.Text;
        }

        var existing = tag.Attributes.FirstOrDefault(a => a.Name == "style");
        var inline = existing is null ? [] : CssParser.Declarations(tag.Text[existing.ValueStart..existing.ValueEnd]);

        // Vrstni red: pravila po specifičnosti, nato obstoječi inline slog, nazadnje pravila z !important.
        var merged = new List<(string Property, string Value)>();
        void Set(string property, string value)
        {
            var index = merged.FindIndex(m => m.Property == property);
            if (index >= 0) merged.RemoveAt(index);
            merged.Add((property, value));
        }

        foreach (var declaration in matched.SelectMany(r => r.Declarations).Where(d => !d.Important)) Set(declaration.Property, declaration.Value);
        foreach (var declaration in inline) Set(declaration.Property, declaration.Value);
        foreach (var declaration in matched.SelectMany(r => r.Declarations).Where(d => d.Important)) Set(declaration.Property, declaration.Value + " !important");

        var style = string.Join("; ", merged.Select(m => $"{m.Property}: {m.Value}")).Replace("\"", "'", StringComparison.Ordinal) + ";";

        if (existing is not null)
        {
            return tag.Text[..existing.ValueStart] + style + tag.Text[existing.ValueEnd..];
        }

        // Nov atribut tik pred ">" ali "/>".
        var insertAt = tag.Text.Length - 1;
        if (tag.SelfClosing) insertAt--;
        while (insertAt > 0 && char.IsWhiteSpace(tag.Text[insertAt - 1])) insertAt--;
        return tag.Text[..insertAt] + $" style=\"{style}\"" + tag.Text[insertAt..];
    }

    // ------------------------------------------------------------------ CSS

    private sealed record Declaration(string Property, string Value, bool Important);

    private sealed record Rule(Selector Selector, List<Declaration> Declarations, int Order = 0);

    private sealed record Compound(string? Tag, string? Id, List<string> Classes)
    {
        public bool Matches(OpenElement element) =>
            (Tag is null || Tag == "*" || string.Equals(Tag, element.Name, StringComparison.OrdinalIgnoreCase))
            && (Id is null || Id == element.Id)
            && Classes.All(element.Classes.Contains);
    }

    private sealed record Selector(List<(char Combinator, Compound Compound)> Steps)
    {
        /// <summary>Specifičnost kot ena številka: id * 10000 + razredi * 100 + elementi.</summary>
        public int Specificity => Steps.Sum(s => (s.Compound.Id is null ? 0 : 10000) + s.Compound.Classes.Count * 100 + (s.Compound.Tag is null or "*" ? 0 : 1));

        public bool Matches(OpenElement element, List<OpenElement> ancestors) =>
            Steps[^1].Compound.Matches(element) && MatchAncestors(Steps.Count - 1, ancestors, ancestors.Count);

        // Korak 'index' je že ujet; preveri korak pred njim glede na kombinator pri 'index'.
        private bool MatchAncestors(int index, List<OpenElement> ancestors, int limit)
        {
            if (index == 0) return true;
            var combinator = Steps[index].Combinator;
            var previous = Steps[index - 1].Compound;
            if (combinator == '>')
            {
                return limit > 0 && previous.Matches(ancestors[limit - 1]) && MatchAncestors(index - 1, ancestors, limit - 1);
            }

            for (var position = limit - 1; position >= 0; position--)
            {
                if (previous.Matches(ancestors[position]) && MatchAncestors(index - 1, ancestors, position))
                {
                    return true;
                }
            }

            return false;
        }

        public static Selector? TryParse(string text)
        {
            if (text.AsSpan().IndexOfAny(":[+~(\\|\"'@") >= 0) return null;
            var normalized = text.Replace(">", " > ", StringComparison.Ordinal);
            var steps = new List<(char, Compound)>();
            var pendingCombinator = ' ';
            foreach (var token in normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token == ">")
                {
                    pendingCombinator = '>';
                    continue;
                }

                var compound = ParseCompound(token);
                if (compound is null) return null;
                steps.Add((steps.Count == 0 ? ' ' : pendingCombinator, compound));
                pendingCombinator = ' ';
            }

            return steps.Count == 0 || pendingCombinator == '>' ? null : new Selector(steps);
        }

        private static Compound? ParseCompound(string token)
        {
            string? tag = null, id = null;
            var classes = new List<string>();
            var i = 0;
            while (i < token.Length)
            {
                var kind = token[i];
                var start = kind is '.' or '#' ? i + 1 : i;
                var end = start;
                while (end < token.Length && (char.IsAsciiLetterOrDigit(token[end]) || token[end] is '-' or '_' or '*')) end++;
                if (end == start) return null;
                var value = token[start..end];
                switch (kind)
                {
                    case '.': classes.Add(value); break;
                    case '#': if (id is not null) return null; id = value; break;
                    default:
                        if (i != 0 || tag is not null) return null;
                        tag = value;
                        break;
                }

                i = end;
            }

            return new Compound(tag, id, classes);
        }
    }

    private static partial class CssParser
    {
        /// <summary>Razčleni CSS. Pravila, ki jih ni mogoče prenesti v atribute, se zapišejo v <paramref name="residual"/>.</summary>
        public static List<Rule> Parse(string css, StringBuilder residual)
        {
            css = CssComment().Replace(css, "");
            var result = new List<Rule>();
            var i = 0;
            while (i < css.Length)
            {
                while (i < css.Length && char.IsWhiteSpace(css[i])) i++;
                if (i >= css.Length) break;

                if (css[i] == '@')
                {
                    var stop = EndOfAtRule(css, i);
                    residual.Append(css, i, stop - i).Append('\n');
                    i = stop;
                    continue;
                }

                var open = css.IndexOf('{', i);
                if (open < 0) break;
                var close = MatchingBrace(css, open);
                var selectorText = css[i..open].Trim();
                var body = css[(open + 1)..Math.Max(open + 1, close)];
                i = close + 1;

                var declarations = Declarations(body).ToList();
                var unparsable = new List<string>();
                foreach (var part in selectorText.Split(','))
                {
                    var selector = Selector.TryParse(part.Trim());
                    if (selector is null) unparsable.Add(part.Trim());
                    else result.Add(new Rule(selector, declarations));
                }

                if (unparsable.Count > 0)
                {
                    residual.Append(string.Join(", ", unparsable)).Append(" {").Append(body.Trim()).Append("}\n");
                }
            }

            return result;
        }

        private static int EndOfAtRule(string css, int start)
        {
            var semicolon = css.IndexOf(';', start);
            var open = css.IndexOf('{', start);
            if (open < 0 || (semicolon >= 0 && semicolon < open)) return semicolon < 0 ? css.Length : semicolon + 1;
            var close = MatchingBrace(css, open);
            return Math.Min(css.Length, close + 1);
        }

        private static int MatchingBrace(string css, int open)
        {
            var depth = 0;
            for (var i = open; i < css.Length; i++)
            {
                if (css[i] == '{') depth++;
                else if (css[i] == '}' && --depth == 0) return i;
            }

            return css.Length;
        }

        /// <summary>Razdeli deklaracije po ';' (ne znotraj oklepajev in narekovajev, npr. url(data:…;base64,…)).</summary>
        public static IEnumerable<Declaration> Declarations(string body)
        {
            var parts = new List<string>();
            var depth = 0;
            char? quote = null;
            var start = 0;
            for (var i = 0; i < body.Length; i++)
            {
                var c = body[i];
                if (quote is not null) { if (c == quote) quote = null; }
                else if (c is '"' or '\'') quote = c;
                else if (c == '(') depth++;
                else if (c == ')' && depth > 0) depth--;
                else if (c == ';' && depth == 0)
                {
                    parts.Add(body[start..i]);
                    start = i + 1;
                }
            }

            parts.Add(body[start..]);

            foreach (var part in parts)
            {
                var colon = part.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0) continue;
                var property = part[..colon].Trim().ToLowerInvariant();
                var value = part[(colon + 1)..].Trim();
                if (property.Length == 0 || value.Length == 0) continue;
                var important = false;
                var bang = value.LastIndexOf('!');
                if (bang >= 0 && value[(bang + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
                {
                    important = true;
                    value = value[..bang].Trim();
                }

                yield return new Declaration(property, value, important);
            }
        }

        [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
        private static partial Regex CssComment();
    }
}
