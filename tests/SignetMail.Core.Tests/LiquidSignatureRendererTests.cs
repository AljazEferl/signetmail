using SignetMail.Core.Models;
using SignetMail.Core.Rendering;

namespace SignetMail.Core.Tests;

public sealed class LiquidSignatureRendererTests
{
    private readonly LiquidSignatureRenderer _renderer = new();

    private static UserProfile User(Func<UserProfile, UserProfile>? customize = null)
    {
        var user = new UserProfile
        {
            Id = "1",
            UserPrincipalName = "ana.novak@primer.si",
            DisplayName = "Ana Novak",
            JobTitle = "Vodja informatike",
            Mail = "ana.novak@primer.si",
            MobilePhone = "+386 41 123 456",
        };
        return customize is null ? user : customize(user);
    }

    private CompiledSignatureTemplate Compile(string html, string? text = null, string? replyHtml = null) =>
        _renderer.Compile(new SignatureTemplateSource
        {
            Id = "test",
            NewHtml = html,
            NewText = text ?? "{{ user.displayName }}",
            ReplyHtml = replyHtml,
        });

    [Fact]
    public async Task Html_values_are_encoded()
    {
        var template = Compile("<b>{{ user.jobTitle }}</b>");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User(u => u with { JobTitle = "<script>alert(1)</script>" }));

        Assert.DoesNotContain("<script>", result.Html);
        Assert.Contains("&lt;script&gt;", result.Html);
    }

    [Fact]
    public async Task Slovene_letters_are_not_turned_into_entities()
    {
        var template = Compile("{{ user.displayName }}");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User(u => u with { DisplayName = "Špela Žužek-Čeh" }));

        Assert.Equal("Špela Žužek-Čeh", result.Html);
    }

    [Fact]
    public async Task Text_version_is_not_html_encoded()
    {
        var template = Compile("x", text: "{{ user.jobTitle }}");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User(u => u with { JobTitle = "R&D <lab>" }));

        Assert.Equal("R&D <lab>", result.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_or_blank_value_hides_conditional_block(string? mobile)
    {
        var template = Compile("{% if user.mobilePhone %}M:{{ user.mobilePhone }}{% endif %}");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User(u => u with { MobilePhone = mobile }));

        Assert.Equal("", result.Html);
    }

    [Fact]
    public async Task Organization_values_are_available_as_org()
    {
        var template = Compile("{{ org.name }}");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User(),
            new Dictionary<string, string> { ["name"] = "Primer d.o.o." });

        Assert.Equal("Primer d.o.o.", result.Html);
    }

    [Fact]
    public async Task Extension_attributes_are_available_as_ext()
    {
        var template = Compile("{{ user.ext.ext1 }}");
        var result = await _renderer.RenderAsync(template, SignatureKind.New,
            User(u => u with { Extensions = new Dictionary<string, string> { ["ext1"] = "Head of IT" } }));

        Assert.Equal("Head of IT", result.Html);
    }

    [Fact]
    public async Task Reply_falls_back_to_new_when_reply_template_is_missing()
    {
        var template = Compile("POLNI");
        var result = await _renderer.RenderAsync(template, SignatureKind.Reply, User());

        Assert.Equal("POLNI", result.Html);
        Assert.Equal(SignatureKind.Reply, result.Kind);
    }

    [Fact]
    public async Task Reply_uses_reply_template_when_present()
    {
        var template = Compile("POLNI", replyHtml: "KRATEK");
        var result = await _renderer.RenderAsync(template, SignatureKind.Reply, User());

        Assert.Equal("KRATEK", result.Html);
    }

    [Fact]
    public async Task Hash_changes_only_when_content_changes()
    {
        var template = Compile("{{ user.jobTitle }}");
        var first = await _renderer.RenderAsync(template, SignatureKind.New, User());
        var same = await _renderer.RenderAsync(template, SignatureKind.New, User());
        var changed = await _renderer.RenderAsync(template, SignatureKind.New, User(u => u with { JobTitle = "Direktorica" }));

        Assert.Equal(first.Hash, same.Hash);
        Assert.NotEqual(first.Hash, changed.Hash);
        Assert.Equal(16, first.Hash.Length);
    }

    [Fact]
    public void Invalid_template_throws_with_template_name()
    {
        var ex = Assert.Throws<TemplateCompilationException>(() => Compile("{% if user.mail %}brez konca"));

        Assert.Equal("test", ex.TemplateId);
        Assert.Equal("new.html", ex.Part);
    }

    [Theory]
    [InlineData("{% for i in (1..2000000000) %}x{% endfor %}")]
    [InlineData("{{ (1..2000000000) | join: ',' }}")]
    [InlineData("{%- for i in (1..n) -%}x{%- endfor -%}")]
    public void Ranges_are_rejected_because_they_are_built_in_memory(string html)
    {
        var ex = Assert.Throws<TemplateCompilationException>(() => Compile(html));

        Assert.Equal("test", ex.TemplateId);
        Assert.Contains("razponi", ex.Message);
    }

    [Fact]
    public async Task Runaway_loops_over_data_are_stopped_by_the_step_limit()
    {
        // Gnezdene zanke nad majhnim seznamom: brez razpona, a še vedno veliko ukazov.
        var inner = string.Concat(Enumerable.Repeat("{% for a in user.ext %}{% for b in user.ext %}{% for c in user.ext %}{% for d in user.ext %}x{% endfor %}{% endfor %}{% endfor %}{% endfor %}", 1));
        var template = Compile(inner);
        var user = User(u => u with { Extensions = Enumerable.Range(0, 60).ToDictionary(i => $"k{i}", i => "v") });

        var ex = await Assert.ThrowsAsync<TemplateCompilationException>(async () => await _renderer.RenderAsync(template, SignatureKind.New, user));

        Assert.Equal("test", ex.TemplateId);
    }

    [Fact]
    public async Task Normal_templates_with_conditions_and_text_with_dots_still_work()
    {
        var template = Compile("{% if user.mobilePhone %}M {{ user.mobilePhone }}{% endif %} ... www.primer.si");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User());

        Assert.Contains("41 123 456", result.Html);
        Assert.Contains("...", result.Html);
    }

    [Fact]
    public async Task Templates_cannot_reach_arbitrary_dotnet_members()
    {
        var template = Compile("[{{ user.GetType }}][{{ user.displayName.GetType }}][{{ org.GetHashCode }}]");
        var result = await _renderer.RenderAsync(template, SignatureKind.New, User());

        Assert.Equal("[][][]", result.Html);
    }

    [Fact]
    public void Disclaimer_keeps_line_breaks_and_vcard_contains_directory_data()
    {
        var renderer = new LiquidSignatureRenderer();
        var compiled = renderer.Compile(new SignatureTemplateSource { Id = "d", NewHtml = "<p>{{ org.disclaimer | escape | newline_to_br }}</p>", NewText = "x" });
        var user = new UserProfile { Id = "1", UserPrincipalName = "ana@primer.si", DisplayName = "Ana Novak", GivenName = "Ana", Surname = "Novak", City = "Maribor", Mail = "ana@primer.si" };
        var html = renderer.RenderAsync(compiled, SignatureKind.New, user, new Dictionary<string, string> { ["disclaimer"] = "Prva vrstica\nDruga <vrstica>" }).AsTask().Result.Html;

        Assert.Contains("Prva vrstica<br", html);
        Assert.Contains("&lt;vrstica&gt;", html);

        var card = SignetMail.Core.Rendering.VcardWriter.Write(user, new Dictionary<string, string> { ["name"] = "Primer, d.o.o." });
        Assert.Contains("N:Novak;Ana;;;", card);
        Assert.Contains("ORG:Primer\\, d.o.o.", card);
        Assert.Contains("ADR;TYPE=WORK:;;;Maribor;;;", card);
    }
}
