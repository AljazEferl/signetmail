using SignetMail.Core.Html;
using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

public sealed class CssInlinerTests
{
    [Fact]
    public void Html_without_style_is_returned_unchanged()
    {
        const string html = "<p class=\"a\">x</p><!--[if mso]><p>m</p><![endif]-->";
        Assert.Equal(html, CssInliner.Inline(html));
    }

    [Fact]
    public void Rules_are_moved_to_style_attributes_and_the_block_is_removed()
    {
        var result = CssInliner.Inline("<style>td{color:#333} .name{font-weight:bold}</style><table><tr><td class=\"name\">A</td></tr></table>");

        Assert.DoesNotContain("<style", result);
        Assert.Contains("<td class=\"name\" style=\"color: #333; font-weight: bold;\">A</td>", result);
    }

    [Fact]
    public void Inline_style_wins_over_rules_but_important_wins_over_inline()
    {
        var result = CssInliner.Inline("<style>p{color:red; margin:0 !important} #x{color:green}</style><p id=\"x\" style=\"color:blue; margin:9px\">t</p>");

        Assert.Contains("color: blue", result);
        Assert.Contains("margin: 0 !important", result);
        Assert.DoesNotContain("margin: 9px", result);
    }

    [Fact]
    public void Specificity_decides_between_rules()
    {
        var result = CssInliner.Inline("<style>.a{color:red} p{color:blue} p.a{margin:0}</style><p class=\"a\">t</p>");

        Assert.Contains("color: red", result); // razred je specifičnejši od elementa, čeprav je pravilo za p kasneje
        Assert.DoesNotContain("color: blue", result);
    }

    [Fact]
    public void Descendant_and_child_combinators_are_supported()
    {
        var result = CssInliner.Inline("<style>table a{color:#06c} tr > td{padding:0}</style><table><tr><td><a>l</a></td></tr></table><a>outside</a>");

        Assert.Contains("<a style=\"color: #06c;\">l</a>", result);
        Assert.Contains("<td style=\"padding: 0;\">", result);
        Assert.Contains("<a>outside</a>", result);
    }

    [Fact]
    public void Pseudo_classes_and_media_queries_stay_in_a_style_block()
    {
        var result = CssInliner.Inline("<style>a{color:red} a:hover{color:blue} @media (max-width:480px){td{display:block}}</style><a>x</a>");

        Assert.Contains("<a style=\"color: red;\">x</a>", result);
        Assert.Contains("a:hover", result);
        Assert.Contains("@media (max-width:480px)", result);
    }

    [Fact]
    public void Comments_conditional_comments_and_self_closing_tags_survive()
    {
        var result = CssInliner.Inline("<style>img{border:0}</style><!--[if mso]><p>m</p><![endif]--><img src=\"a.png\"/><br>");

        Assert.Contains("<!--[if mso]><p>m</p><![endif]-->", result);
        Assert.Contains("<img src=\"a.png\" style=\"border: 0;\"/>", result);
        Assert.EndsWith("<br>", result);
    }

    [Fact]
    public void Quotes_and_semicolons_inside_values_are_kept()
    {
        var result = CssInliner.Inline("<style>.f{font-family:\"Segoe UI\",Arial; background:url(data:image/png;base64,AAA)}</style><div class=\"f\">x</div>");

        Assert.Contains("font-family: 'Segoe UI',Arial", result);
        Assert.Contains("url(data:image/png;base64,AAA)", result);
    }

    [Fact]
    public void Block_marked_data_inline_false_is_left_alone()
    {
        const string html = "<style data-inline=\"false\">p{color:red}</style><p>x</p>";
        Assert.Equal(html, CssInliner.Inline(html));
    }

    [Fact]
    public async Task Renderer_inlines_styles_after_liquid_is_rendered()
    {
        var renderer = new LiquidSignatureRenderer();
        var compiled = renderer.Compile(new SignatureTemplateSource
        {
            Id = "t",
            NewHtml = "<style>.n{color:#c00}</style><b class=\"n\">{{ user.displayName }}</b>",
            NewText = "{{ user.displayName }}",
        });

        var user = new UserProfile { Id = "1", UserPrincipalName = "a@b.si", DisplayName = "Ana" };
        var rendered = await renderer.RenderAsync(compiled, SignatureKind.New, user);

        Assert.Equal("<b class=\"n\" style=\"color: #c00;\">Ana</b>", rendered.Html);
    }
}
