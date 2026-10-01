using SignetMail.Core.Html;

namespace SignetMail.Core.Tests;

public sealed class SignatureHtmlSanitizerTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>", "<script>")]
    [InlineData("<SCRIPT SRC=//x.example/a.js></SCRIPT>", "<script>")]
    [InlineData("<div onclick=\"x()\">a</div>", "event handler (onclick)")]
    [InlineData("<img src=\"https://a.si/l.png\" onerror=alert(1)>", "event handler (onerror)")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript: link")]
    [InlineData("<a href=\"java&#9;script:alert(1)\">x</a>", "javascript: link")]
    [InlineData("<a href=\" JaVaScRiPt:alert(1)\">x</a>", "javascript: link")]
    [InlineData("<a href=\"data:text/html;base64,AAAA\">x</a>", "data: link")]
    [InlineData("<iframe src=\"https://evil.example\"></iframe>", "<iframe>")]
    [InlineData("<svg onload=alert(1)></svg>", "<svg>")]
    [InlineData("<form action=\"https://evil.example\"><input name=p></form>", "<form>")]
    [InlineData("<p style=\"width:expression(alert(1))\">x</p>", "style (width)")]
    [InlineData("<p style=\"background:url(javascript:alert(1))\">x</p>", "style (background)")]
    public void Dangerous_constructs_are_removed_and_reported(string input, string expected)
    {
        var (html, dangerous, _) = SignatureHtmlSanitizer.Sanitize(input);

        Assert.Contains(expected, dangerous);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onerror", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onload", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Broken_markup_cannot_smuggle_a_tag_through()
    {
        var (html, _, _) = SignatureHtmlSanitizer.Sanitize("<scr<script>ipt>alert(1)</scr</script>ipt><<script>script>x<</script>/script>");

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Output_only_contains_allowed_tags_and_encoded_text()
    {
        var (html, _, _) = SignatureHtmlSanitizer.Sanitize("a < b && c > d <3 </");

        Assert.Equal("a &lt; b &amp;&amp; c &gt; d &lt;3 &lt;/", html);
    }

    [Fact]
    public void Ordinary_signature_markup_is_preserved()
    {
        const string input = "<table cellpadding=\"0\" cellspacing=\"0\" role=\"presentation\"><tr><td style=\"font-family:Arial,sans-serif;color:#1f2937\"><b>Ana</b><br><a href=\"https://primer.si/?a=1&amp;b=2\">primer.si</a><img src=\"https://primer.si/logo.png\" width=\"80\" alt=\"Logo\"></td></tr></table>";

        var (html, dangerous, warnings) = SignatureHtmlSanitizer.Sanitize(input);

        Assert.Equal(input, html);
        Assert.Empty(dangerous);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Liquid_is_preserved_in_text_attributes_and_styles()
    {
        const string input = "{%- assign accent = org.accentColor | default: \"#0f766e\" -%}<td style=\"border-left:3px solid {{ accent }}\"><a href=\"mailto:{{ user.mail }}\">{{ user.mail }}</a>{% if user.jobTitle %}<br>{{ user.jobTitle }}{% endif %}<img src=\"{{ org.logoUrl }}\"></td>";

        var (html, dangerous, _) = SignatureHtmlSanitizer.Sanitize(input);

        Assert.Empty(dangerous);
        Assert.Equal(input, html);
    }

    [Fact]
    public void Unsupported_but_harmless_things_are_dropped_with_a_warning()
    {
        var (html, dangerous, warnings) = SignatureHtmlSanitizer.Sanitize(
            "<html><head><style>.a{color:red}</style></head><body><p class=\"MsoNormal\" style=\"mso-line-height-rule:exactly;color:red\">x<o:p></o:p></p><img src=\"data:image/png;base64,AAAA\"><a href=\"/relative\">r</a></body></html>");

        Assert.Equal("<p style=\"color:red\">x</p><img><a>r</a>", html);
        Assert.Empty(dangerous);
        Assert.Contains(warnings, w => w.Contains("<head>"));
        Assert.Contains(warnings, w => w.Contains("data:"));
        Assert.Contains(warnings, w => w.Contains("relative"));
    }

    [Fact]
    public void Very_deep_nesting_and_oversized_input_are_handled()
    {
        var deep = string.Concat(Enumerable.Repeat("<div>", 5000)) + "x";
        Assert.Contains("x", SignatureHtmlSanitizer.Sanitize(deep).Html);

        Assert.Throws<ArgumentException>(() => SignatureHtmlSanitizer.Run(new string('a', HtmlParser.MaxLength + 1)));
    }
}
