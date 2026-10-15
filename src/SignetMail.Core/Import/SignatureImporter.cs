using System.Text;
using System.Text.RegularExpressions;
using SignetMail.Core.Html;
using SignetMail.Core.Models;

namespace SignetMail.Core.Import;

/// <summary>Ena opomba uvoza: koda (za prevod v vmesniku) in podrobnost (npr. ime spremenljivke ali odstranjen element).</summary>
public sealed record ImportNote(string Code, string? Detail = null);

/// <summary>Kaj je bilo v podpisu nadomeščeno s spremenljivko (npr. "Ana Novak" → user.displayName, 2×).</summary>
public sealed record ImportReplacement(string Variable, string Source, int Count);

public sealed record ImportResult(
    string Html,
    string Text,
    IReadOnlyList<ImportReplacement> Replacements,
    IReadOnlyList<ImportNote> Notes);

/// <summary>
/// Pretvori obstoječ podpis (iz Outlooka, CodeTwo, Signature 365 …) v SignetMail predlogo.
/// Dva načina, ki se dopolnjujeta:
///  1. Poznane oznake (npr. CodeTwo <c>{First name}</c>, <c>%DisplayName%</c>) se pretvorijo v Liquid spremenljivke.
///  2. Vzorčna oseba: njeni pravi podatki v prilepljenem podpisu (ime, funkcija, telefon, e-pošta …) se nadomestijo
///     s spremenljivkami; enako velja za podatke organizacije (ime, naslov, spletna stran, logotip).
/// Nato se HTML očisti (skripte ipd.), vrstice z neobveznimi polji (telefon, funkcija …) pa se zavijejo v
/// <c>{% if %}</c>, da prazna polja ne pustijo "T: " brez številke.
/// </summary>
public static partial class SignatureImporter
{
    private static readonly HashSet<string> OptionalVariables =
        ["user.jobTitle", "user.department", "user.mobilePhone", "user.businessPhone", "user.officeLocation", "user.fax",
         "user.streetAddress", "user.city", "user.postalCode", "user.state", "user.country"];

    private static readonly HashSet<string> Blocks = ["tr", "p", "div", "li"];
    private static readonly HashSet<string> BlockLike = ["table", "thead", "tbody", "tfoot", "tr", "td", "th", "div", "p", "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "pre", "center"];
    private const int MaxStaticLabelLength = 40;

    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.Ordinal)
    {
        ["displayname"] = "displayName", ["name"] = "displayName", ["fullname"] = "displayName", ["username"] = "displayName",
        ["firstname"] = "givenName", ["givenname"] = "givenName",
        ["lastname"] = "surname", ["surname"] = "surname", ["familyname"] = "surname",
        ["title"] = "jobTitle", ["jobtitle"] = "jobTitle", ["position"] = "jobTitle",
        ["department"] = "department",
        ["company"] = "companyName", ["companyname"] = "companyName", ["organization"] = "companyName", ["organisation"] = "companyName",
        ["email"] = "mail", ["mail"] = "mail", ["emailaddress"] = "mail",
        ["upn"] = "upn", ["userprincipalname"] = "upn",
        ["phone"] = "businessPhone", ["telephone"] = "businessPhone", ["tel"] = "businessPhone", ["businessphone"] = "businessPhone", ["workphone"] = "businessPhone", ["phonenumber"] = "businessPhone",
        ["mobile"] = "mobilePhone", ["mobilephone"] = "mobilePhone", ["cell"] = "mobilePhone", ["cellphone"] = "mobilePhone", ["gsm"] = "mobilePhone",
        ["office"] = "officeLocation", ["officelocation"] = "officeLocation", ["location"] = "officeLocation",
        ["fax"] = "fax", ["faxnumber"] = "fax", ["facsimile"] = "fax",
        ["street"] = "streetAddress", ["streetaddress"] = "streetAddress",
        ["city"] = "city", ["town"] = "city", ["locality"] = "city",
        ["postalcode"] = "postalCode", ["zip"] = "postalCode", ["zipcode"] = "postalCode", ["postcode"] = "postalCode",
        ["state"] = "state", ["province"] = "state", ["region"] = "state", ["stateorprovince"] = "state",
        ["country"] = "country", ["countryorregion"] = "country",
        // Exchange (pravilo prenosa, %%…%%) in Outlookove oznake
        ["windowsemailaddress"] = "mail", ["primarysmtpaddress"] = "mail", ["firstandlastname"] = "displayName",
        ["mobilenumber"] = "mobilePhone", ["mobiletelephone"] = "mobilePhone", ["officephone"] = "businessPhone", ["phonework"] = "businessPhone",
    };

    // {X} CodeTwo/Exclaimer, %X%, ##X##, <<X>>, [[X]]. {{X}} (Signature 365) in %%X%% (Exchange) pretvori Convert najprej v {X}.
    [GeneratedRegex(@"(?<!\{)\{(?<c>[A-Za-z/][^{}<>]{0,40})\}(?!\})|%(?<p>[A-Za-z][A-Za-z0-9 _.\-]{0,30})%|##(?<h>[A-Za-z][^#<>]{0,30})##|<<(?<a>[A-Za-z][^<>]{0,30})>>|\[\[(?<b>[A-Za-z][^\[\]<>]{0,30})\]\]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"\{\{[^}]*\}\}|\{%[^%]*%\}|\d+")]
    private static partial Regex LiquidOrPlaceholder();

    [GeneratedRegex(@"\{\{\s*(?<n>[A-Za-z][A-Za-z0-9 _\-]{0,40}?)\s*\}\}|%%(?<n>[A-Za-z][A-Za-z0-9_]{0,40})%%", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ForeignToken();

    [GeneratedRegex(@"\{\{\s*(user\.[A-Za-z0-9_.]+)")]
    private static partial Regex UserVariable();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\{% if [^%]*%\}$")]
    private static partial Regex OpeningIf();

    [GeneratedRegex(@"\n(\{% endif %\})+$")]
    private static partial Regex ClosedIf();

    private sealed class Context
    {
        public Dictionary<string, (string Source, int Count)> Counts { get; } = new(StringComparer.Ordinal);
        public List<ImportNote> Notes { get; } = [];
        public HashSet<string> Unrecognized { get; } = new(StringComparer.Ordinal);

        public void Count(string variable, string source)
        {
            Counts[variable] = Counts.TryGetValue(variable, out var existing) ? (existing.Source, existing.Count + 1) : (source, 1);
        }
    }

    private sealed record Candidate(string Value, string Variable, StringComparison Comparison);

    public static ImportResult Convert(string html, UserProfile? sample = null, IReadOnlyDictionary<string, string>? organization = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        var context = new Context();
        // {{X}} bi sanitizer obravnaval kot Liquid, %%X%% pa bi ujel vzorec %X%: oboje najprej pretvorimo v {X}.
        html = ForeignToken().Replace(html, m =>
        {
            var name = m.Groups["n"].Value.Trim();
            if (Resolve(name, out _, out _) is not null) return "{" + name + "}";
            context.Unrecognized.Add(m.Value);
            return m.Value;
        });
        var document = SignatureHtmlSanitizer.Run(html);
        foreach (var item in document.Dangerous) context.Notes.Add(new("removed.dangerous", item));
        foreach (var item in document.Warnings) context.Notes.Add(new("removed.unsupported", item));

        var nodes = document.Nodes;
        TokenPass(nodes, context);
        GroupRemoveIfEmpty(nodes, context);

        var candidates = BuildCandidates(sample, organization);
        ValuePass(nodes, candidates, sample, context);
        WrapOptional(nodes, new HashSet<HtmlElement>());

        var finalHtml = document.ToHtml().Trim();
        var finalText = ToText(nodes, document);

        var replacements = context.Counts
            .OrderByDescending(kv => kv.Value.Count)
            .Select(kv => new ImportReplacement(kv.Key, kv.Value.Source, kv.Value.Count))
            .ToList();

        if (sample is not null)
        {
            foreach (var (variable, value) in SampleFields(sample))
            {
                // "Ana" in "Novak" nista "ne najdena", če je bilo najdeno celotno ime ("Ana Novak").
                var covered = context.Counts.ContainsKey(variable)
                    || context.Counts.Values.Any(c => c.Source.Contains(value, StringComparison.OrdinalIgnoreCase));
                if (value.Length >= 3 && !covered)
                {
                    context.Notes.Add(new("notFound", variable));
                }
            }
        }

        foreach (var token in context.Unrecognized) context.Notes.Add(new("unrecognized", token));
        if (replacements.Count == 0) context.Notes.Add(new("noVariables"));

        return new ImportResult(finalHtml, finalText, replacements, context.Notes);
    }

    // ------------------------------------------------------------ oznake (CodeTwo, %X%, ##X## …)

    private static string? Resolve(string rawName, out bool asLink, out string? scheme)
    {
        asLink = false;
        scheme = null;
        var normalized = new string(rawName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        if (normalized.EndsWith("aslink", StringComparison.Ordinal))
        {
            normalized = normalized[..^"aslink".Length];
            asLink = true;
        }

        string? variable = null;
        if (KnownNames.TryGetValue(normalized, out var known))
        {
            variable = "user." + known;
        }
        else if (Regex.Match(normalized, "^(?:extensionattribute|customattribute|extattr|attribute)([1-9]|1[0-5])$") is { Success: true } ext)
        {
            variable = "user.ext.ext" + ext.Groups[1].Value;
        }

        if (variable is null) return null;
        if (asLink)
        {
            scheme = variable switch
            {
                "user.mail" => "mailto",
                "user.mobilePhone" or "user.businessPhone" => "tel",
                _ => null,
            };
            if (scheme is null) asLink = false;
        }

        return variable;
    }

    private static List<HtmlNode> ExpandTokens(string text, Context context)
    {
        var result = new List<HtmlNode>();
        var last = 0;
        foreach (Match match in TokenPattern().Matches(text))
        {
            var braces = match.Groups["c"].Success;
            var name = match.Groups["c"].Success ? match.Groups["c"].Value
                : match.Groups["p"].Success ? match.Groups["p"].Value
                : match.Groups["h"].Success ? match.Groups["h"].Value
                : match.Groups["a"].Success ? match.Groups["a"].Value
                : match.Groups["b"].Value;
            name = name.Trim();

            // Oznaki za pogojni izbris (CodeTwo) obdelamo posebej.
            if (braces && name.Equals("RT", StringComparison.OrdinalIgnoreCase) || name.Equals("/RT", StringComparison.OrdinalIgnoreCase)) continue;

            var variable = Resolve(name, out var asLink, out var scheme);
            if (variable is null)
            {
                if (braces) context.Unrecognized.Add(match.Value);
                continue;
            }

            if (match.Index > last) result.Add(new HtmlText(text[last..match.Index]));
            var placeholder = "{{ " + variable + " }}";
            if (asLink)
            {
                var anchor = new HtmlElement("a");
                anchor.Attributes.Add(new("href", scheme == "tel" ? $"tel:{{{{ {variable} | replace: ' ', '' }}}}" : $"{scheme}:{placeholder}"));
                anchor.Children.Add(new HtmlText(placeholder));
                result.Add(anchor);
            }
            else
            {
                result.Add(new HtmlText(placeholder));
            }

            context.Count(variable, match.Value);
            last = match.Index + match.Length;
        }

        if (last == 0) return [new HtmlText(text)];
        if (last < text.Length) result.Add(new HtmlText(text[last..]));
        return result;
    }

    private static string ExpandTokensInString(string value, Context context)
    {
        var nodes = ExpandTokens(value, context);
        return string.Concat(nodes.Select(n => n is HtmlText t ? t.Value : ""));
    }

    private static void TokenPass(List<HtmlNode> children, Context context)
    {
        for (var i = 0; i < children.Count; i++)
        {
            switch (children[i])
            {
                case HtmlText text:
                    var expanded = ExpandTokens(text.Value, context);
                    if (expanded.Count != 1 || expanded[0] is not HtmlText)
                    {
                        children.RemoveAt(i);
                        children.InsertRange(i, expanded);
                        i += expanded.Count - 1;
                    }
                    else if (!ReferenceEquals(expanded[0], text))
                    {
                        text.Value = ((HtmlText)expanded[0]).Value;
                    }

                    break;
                case HtmlElement element:
                    for (var k = 0; k < element.Attributes.Count; k++)
                    {
                        var (key, value) = element.Attributes[k];
                        if (key is "href" or "src" or "alt" or "title")
                        {
                            element.Attributes[k] = new(key, ExpandTokensInString(value, context));
                        }
                    }

                    TokenPass(element.Children, context);
                    break;
            }
        }
    }

    // ------------------------------------------------------------ CodeTwo {RT}...{/RT}

    /// <summary>{RT} … {/RT}: odstrani besedilo, če je prvo polje v njem prazno → {% if polje %} … {% endif %}.</summary>
    private static void GroupRemoveIfEmpty(List<HtmlNode> children, Context context)
    {
        foreach (var child in children.OfType<HtmlElement>()) GroupRemoveIfEmpty(child.Children, context);

        while (true)
        {
            var open = children.FindIndex(n => n is HtmlText t && t.Value.Contains("{RT}", StringComparison.OrdinalIgnoreCase));
            if (open < 0) break;
            var openText = (HtmlText)children[open];
            var openAt = openText.Value.IndexOf("{RT}", StringComparison.OrdinalIgnoreCase);

            var close = children.FindIndex(open, n => n is HtmlText t && t.Value.Contains("{/RT}", StringComparison.OrdinalIgnoreCase)
                && (children.IndexOf(n) != open || t.Value.IndexOf("{/RT}", openAt, StringComparison.OrdinalIgnoreCase) >= 0));
            if (close < 0)
            {
                openText.Value = openText.Value.Remove(openAt, 4);
                context.Notes.Add(new("removed.unsupported", "{RT} without {/RT}"));
                continue;
            }

            var closeText = (HtmlText)children[close];
            var closeAt = close == open
                ? closeText.Value.IndexOf("{/RT}", openAt + 4, StringComparison.OrdinalIgnoreCase)
                : closeText.Value.IndexOf("{/RT}", StringComparison.OrdinalIgnoreCase);

            var content = new List<HtmlNode>();
            var before = openText.Value[..openAt];
            string after;
            if (close == open)
            {
                content.Add(new HtmlText(openText.Value[(openAt + 4)..closeAt]));
                after = openText.Value[(closeAt + 5)..];
            }
            else
            {
                content.Add(new HtmlText(openText.Value[(openAt + 4)..]));
                for (var k = open + 1; k < close; k++) content.Add(children[k]);
                content.Add(new HtmlText(closeText.Value[..closeAt]));
                after = closeText.Value[(closeAt + 5)..];
            }

            var variable = content.Select(Variables).SelectMany(v => v).FirstOrDefault(v => v != "#liquid");
            var replacement = new List<HtmlNode>();
            if (before.Length > 0) replacement.Add(new HtmlText(before));
            if (variable is null)
            {
                replacement.AddRange(content);
            }
            else
            {
                var wrapper = new HtmlElement("#if") { Condition = variable };
                wrapper.Children.AddRange(content);
                replacement.Add(wrapper);
            }

            if (after.Length > 0) replacement.Add(new HtmlText(after));
            children.RemoveRange(open, close - open + 1);
            children.InsertRange(open, replacement);
        }
    }

    // ------------------------------------------------------------ vzorčna oseba in organizacija

    private static IEnumerable<(string Variable, string Value)> SampleFields(UserProfile user)
    {
        static string V(string? s) => string.IsNullOrWhiteSpace(s) ? "" : s.Trim();
        yield return ("user.displayName", V(user.DisplayName));
        yield return ("user.givenName", V(user.GivenName));
        yield return ("user.surname", V(user.Surname));
        yield return ("user.jobTitle", V(user.JobTitle));
        yield return ("user.department", V(user.Department));
        yield return ("user.companyName", V(user.CompanyName));
        yield return ("user.officeLocation", V(user.OfficeLocation));
        yield return ("user.mail", V(user.Mail));
        yield return ("user.mobilePhone", V(user.MobilePhone));
        yield return ("user.businessPhone", V(user.BusinessPhone));
        yield return ("user.fax", V(user.Fax));
        yield return ("user.streetAddress", V(user.StreetAddress));
        yield return ("user.city", V(user.City));
        yield return ("user.postalCode", V(user.PostalCode));
        yield return ("user.country", V(user.Country));
    }

    private static List<Candidate> BuildCandidates(UserProfile? sample, IReadOnlyDictionary<string, string>? organization)
    {
        var all = new List<Candidate>();
        // Podatki organizacije imajo prednost: ime podjetja je stalno, uporabnikov companyName pa je lahko prazen.
        if (organization is not null)
        {
            foreach (var (key, value) in organization)
            {
                if (value.Trim().Length >= 3 && key.All(c => char.IsLetterOrDigit(c) || c == '_'))
                {
                    all.Add(new(value.Trim(), "org." + key, StringComparison.Ordinal));
                }
            }
        }

        if (sample is not null)
        {
            foreach (var (variable, value) in SampleFields(sample))
            {
                if (value.Length >= 3)
                {
                    all.Add(new(value, variable, variable == "user.mail" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                }
            }

            if (!string.IsNullOrWhiteSpace(sample.UserPrincipalName) && !string.Equals(sample.UserPrincipalName, sample.Mail, StringComparison.OrdinalIgnoreCase))
            {
                all.Add(new(sample.UserPrincipalName.Trim(), "user.upn", StringComparison.OrdinalIgnoreCase));
            }

            foreach (var (key, value) in sample.Extensions)
            {
                if (value.Trim().Length >= 3 && key.All(char.IsLetterOrDigit))
                {
                    all.Add(new(value.Trim(), "user.ext." + key, StringComparison.Ordinal));
                }
            }
        }

        // Najdaljša vrednost najprej ("Ana Novak" pred "Ana"); pri enaki vrednosti ostane prva (organizacija).
        return all
            .GroupBy(c => c.Value, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderByDescending(c => c.Value.Length)
            .ToList();
    }

    private static string ReplaceValues(string text, List<Candidate> candidates, Context context)
    {
        if (candidates.Count == 0 || text.Length == 0) return text;
        var builder = new StringBuilder();
        var pos = 0;
        foreach (Match literal in LiquidOrPlaceholder().Matches(text).Append(null!))
        {
            var end = literal is null ? text.Length : literal.Index;
            builder.Append(ReplaceSegment(text[pos..end], candidates, context));
            if (literal is null) break;
            builder.Append(literal.Value);
            pos = literal.Index + literal.Length;
        }

        return builder.ToString();
    }

    private static string ReplaceSegment(string text, List<Candidate> candidates, Context context)
    {
        var builder = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            Candidate? hit = null;
            foreach (var candidate in candidates)
            {
                var value = candidate.Value;
                if (i + value.Length > text.Length) continue;
                if (string.Compare(text, i, value, 0, value.Length, candidate.Comparison) != 0) continue;
                if (i > 0 && char.IsLetterOrDigit(text[i - 1]) && char.IsLetterOrDigit(value[0])) continue;
                var next = i + value.Length;
                if (next < text.Length && char.IsLetterOrDigit(text[next]) && char.IsLetterOrDigit(value[^1])) continue;
                hit = candidate;
                break;
            }

            if (hit is null)
            {
                builder.Append(text[i]);
                i++;
                continue;
            }

            builder.Append("{{ ").Append(hit.Variable).Append(" }}");
            context.Count(hit.Variable, hit.Value);
            i += hit.Value.Length;
        }

        return builder.ToString();
    }

    private static string Digits(string value) => new(value.Where(char.IsAsciiDigit).ToArray());

    private static void ValuePass(List<HtmlNode> children, List<Candidate> candidates, UserProfile? sample, Context context)
    {
        foreach (var child in children)
        {
            switch (child)
            {
                case HtmlText text:
                    text.Value = ReplaceValues(text.Value, candidates, context);
                    break;
                case HtmlElement element:
                    for (var k = 0; k < element.Attributes.Count; k++)
                    {
                        var (key, value) = element.Attributes[k];
                        if (key == "href" && value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) && TelVariable(value, sample) is { } telVariable)
                        {
                            element.Attributes[k] = new(key, $"tel:{{{{ {telVariable} | replace: ' ', '' }}}}");
                            context.Count(telVariable, value);
                        }
                        else if (key is "href" or "src" or "alt" or "title")
                        {
                            element.Attributes[k] = new(key, ReplaceValues(value, candidates, context));
                        }
                    }

                    ValuePass(element.Children, candidates, sample, context);
                    break;
            }
        }
    }

    private static string? TelVariable(string href, UserProfile? sample)
    {
        if (sample is null) return null;
        var digits = Digits(href);
        if (digits.Length < 6) return null;
        if (!string.IsNullOrWhiteSpace(sample.MobilePhone) && Digits(sample.MobilePhone) == digits) return "user.mobilePhone";
        if (!string.IsNullOrWhiteSpace(sample.BusinessPhone) && Digits(sample.BusinessPhone) == digits) return "user.businessPhone";
        return null;
    }

    // ------------------------------------------------------------ neobvezna polja → {% if %}

    private static IEnumerable<string> Variables(HtmlNode node)
    {
        switch (node)
        {
            case HtmlText text:
                foreach (Match m in UserVariable().Matches(text.Value)) yield return m.Groups[1].Value.TrimEnd('.');
                if (text.Value.Contains('')) yield return "#liquid";
                break;
            case HtmlElement { Name: "#if" }:
                // Že zavito: ne šteje več.
                break;
            case HtmlElement element:
                foreach (var (_, value) in element.Attributes)
                {
                    foreach (Match m in UserVariable().Matches(value)) yield return m.Groups[1].Value.TrimEnd('.');
                    if (value.Contains('')) yield return "#liquid";
                }

                foreach (var child in element.Children)
                {
                    foreach (var variable in Variables(child)) yield return variable;
                }

                break;
        }
    }

    private static string StaticText(HtmlNode node)
    {
        var builder = new StringBuilder();
        void Walk(HtmlNode n)
        {
            switch (n)
            {
                case HtmlText t:
                    builder.Append(UserVariable().Replace(t.Value, ""));
                    break;
                case HtmlElement { Name: "#if" }:
                    break;
                case HtmlElement e:
                    foreach (var c in e.Children) Walk(c);
                    break;
            }
        }

        Walk(node);
        return Whitespace().Replace(builder.ToString().Replace("{{", "").Replace("}}", ""), " ").Trim();
    }

    private static bool ContainsImage(HtmlNode node) =>
        node is HtmlElement e && (e.Name == "img" || e.Children.Any(ContainsImage));

    private static bool ContainsBlock(HtmlNode node) =>
        node is HtmlElement e && e.Name != "#if" && (BlockLike.Contains(e.Name) || e.Children.Any(ContainsBlock));

    /// <summary>Če vsebuje vsebina natanko eno neobvezno spremenljivko in malo drugega besedila (npr. "T: "), vrne jo.</summary>
    private static string? SingleOptional(IReadOnlyList<HtmlNode> nodes)
    {
        var variables = nodes.SelectMany(Variables).Distinct().ToList();
        if (variables.Count != 1) return null;
        var variable = variables[0];
        if (!OptionalVariables.Contains(variable) && !variable.StartsWith("user.ext.", StringComparison.Ordinal)) return null;
        if (nodes.Any(ContainsImage)) return null;
        var label = string.Concat(nodes.Select(StaticText));
        return label.Length <= MaxStaticLabelLength ? variable : null;
    }

    private static void WrapOptional(List<HtmlNode> children, HashSet<HtmlElement> done)
    {
        // Najprej otroci (od spodaj navzgor), da se zavije najmanjša ustrezna enota.
        foreach (var element in children.OfType<HtmlElement>().Where(e => e.Name != "#if")) WrapOptional(element.Children, done);

        // Vrstice, ločene z <br>, znotraj istega starša.
        if (children.Any(n => n is HtmlElement { Name: "br" }))
        {
            var lines = new List<List<HtmlNode>>();
            var current = new List<HtmlNode>();
            foreach (var node in children)
            {
                current.Add(node);
                if (node is HtmlElement { Name: "br" })
                {
                    lines.Add(current);
                    current = [];
                }
            }

            if (current.Count > 0) lines.Add(current);

            var rebuilt = new List<HtmlNode>();
            foreach (var line in lines)
            {
                if (!line.Any(ContainsBlock) && SingleOptional(line) is { } variable)
                {
                    var wrapper = new HtmlElement("#if") { Condition = variable };
                    wrapper.Children.AddRange(line);
                    rebuilt.Add(wrapper);
                }
                else
                {
                    rebuilt.AddRange(line);
                }
            }

            children.Clear();
            children.AddRange(rebuilt);
        }

        // Cele vrstice/odstavki/seznami.
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is HtmlElement element && Blocks.Contains(element.Name) && !done.Contains(element)
                && SingleOptional([element]) is { } variable)
            {
                var wrapper = new HtmlElement("#if") { Condition = variable };
                wrapper.Children.Add(element);
                children[i] = wrapper;
                done.Add(element);
            }
        }
    }

    // ------------------------------------------------------------ besedilna verzija

    private static string ToText(List<HtmlNode> nodes, SanitizedDocument document)
    {
        var builder = new StringBuilder();

        void EnsureNewline()
        {
            if (builder.Length == 0) return;
            var tail = builder.ToString(Math.Max(0, builder.Length - 40), Math.Min(40, builder.Length));
            if (tail.EndsWith('\n') || OpeningIf().IsMatch(tail) || ClosedIf().IsMatch(tail)) return;
            builder.Append('\n');
        }

        void Walk(HtmlNode node)
        {
            switch (node)
            {
                case HtmlText text:
                    var collapsed = Whitespace().Replace(text.Value, " ");
                    // Presledek med dvema oznakama ({% endif %} {% if %}) ali na začetku vrstice nima pomena.
                    if (collapsed == " " && (builder.Length == 0 || builder[^1] == '\n' || builder.ToString().EndsWith("%}", StringComparison.Ordinal))) break;
                    builder.Append(collapsed);
                    break;
                case HtmlElement { Name: "#if" } wrapper:
                    builder.Append("{% if ").Append(wrapper.Condition).Append(" %}");
                    foreach (var child in wrapper.Children) Walk(child);
                    builder.Append("{% endif %}");
                    break;
                case HtmlElement { Name: "br" }:
                    builder.Append('\n');
                    break;
                case HtmlElement { Name: "img" or "hr" }:
                    break;
                case HtmlElement element:
                    var block = BlockLike.Contains(element.Name) && element.Name is not ("td" or "th");
                    if (block) EnsureNewline();
                    foreach (var child in element.Children) Walk(child);
                    if (element.Name is "td" or "th") builder.Append("  ");
                    if (block) EnsureNewline();
                    if (element.Name == "a" && element.GetAttribute("href") is { } href
                        && (href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                        && !builder.ToString().Contains(href, StringComparison.OrdinalIgnoreCase))
                    {
                        builder.Append(" (").Append(href).Append(')');
                    }

                    break;
            }
        }

        foreach (var node in nodes) Walk(node);

        var lines = document.Restore(builder.ToString()).Split('\n').Select(l => l.TrimEnd().TrimStart()).ToList();
        var result = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                if (++blank > 1) continue;
            }
            else
            {
                blank = 0;
            }

            result.Append(line).Append('\n');
        }

        return result.ToString().Trim();
    }
}
