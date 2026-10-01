using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignetMail.Api.Tests;

/// <summary>Uvoz obstoječih podpisov in varnostno preverjanje HTML-ja pri shranjevanju osnutkov.</summary>
public sealed class ImportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, string Slug, Guid? ParentId);
    private sealed record Created(Guid Id);
    private sealed record Replacement(string Variable, string Source, int Count);
    private sealed record Note(string Code, string? Detail);
    private sealed record Imported(string Html, string Text, string PreviewHtml, string PreviewText, string SampleUpn, string SampleDisplayName, List<Replacement> Replacements, List<Note> Notes);
    private sealed record Preview(string Html, string Text);

    private const string Existing = """
        <table cellpadding="0" cellspacing="0"><tr><td>
        <p><b>Ana Novak</b></p><p>Vodja informatike</p>
        <p>T: <a href="tel:+38623005000">+386 2 300 50 00</a></p>
        <p><a href="mailto:ana.novak@primer.si">ana.novak@primer.si</a></p>
        <p>Primer d.o.o.<br>Obrežna ulica 170, 2000 Maribor</p></td></tr></table>
        """;

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, string url, object body) => client.PostAsJsonAsync(url, body, Json);

    private async Task<(HttpClient Owner, Guid Root)> Setup()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        return (owner, root);
    }

    [Fact]
    public async Task Existing_signature_is_converted_previewed_and_saved_as_a_draft()
    {
        var (owner, root) = await Setup();

        var imported = await Read<Imported>(await Post(owner, "/api/portal/import", new { organizationId = root, html = Existing }));

        Assert.Equal(Owner, imported.SampleUpn);
        Assert.Contains("{{ user.displayName }}", imported.Html);
        Assert.Contains("mailto:{{ user.mail }}", imported.Html);
        Assert.Contains("{% if user.businessPhone %}", imported.Html);
        Assert.Contains("Ana Novak", imported.PreviewHtml);
        Assert.DoesNotContain("{{", imported.PreviewHtml);
        Assert.Contains(imported.Replacements, r => r.Variable == "user.displayName");

        // Osnutek: običajna pot (ustvari + shrani), torej tudi revizija in odobritev Admina.
        var slug = $"uvoz-{Guid.NewGuid():N}"[..16];
        var templateId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/templates", new { slug, name = "Uvožen podpis" }))).Id;
        var save = await owner.PutAsJsonAsync($"/api/portal/templates/{templateId}",
            new { name = "Uvožen podpis", description = (string?)null, newHtml = imported.Html, newText = imported.Text, replyHtml = (string?)null, replyText = (string?)null }, Json);
        Assert.True(save.IsSuccessStatusCode, await save.Content.ReadAsStringAsync());

        var preview = await Read<Preview>(await Post(owner, $"/api/portal/templates/{templateId}/preview", new { source = "draft" }));
        Assert.Contains("Ana Novak", preview.Html);
    }

    [Fact]
    public async Task Pasted_script_is_removed_and_reported_not_stored()
    {
        var (owner, root) = await Setup();

        var imported = await Read<Imported>(await Post(owner, "/api/portal/import",
            new { organizationId = root, html = "<p onclick=\"x()\">Ana Novak<script>alert(1)</script></p>" }));

        Assert.DoesNotContain("script", imported.Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", imported.Html);
        Assert.Contains(imported.Notes, n => n.Code == "removed.dangerous" && n.Detail == "<script>");
    }

    [Fact]
    public async Task Import_checks_permissions_and_input()
    {
        var (owner, root) = await Setup();
        var stranger = await factory.CreateUserClientAsync("nihce@primer.si");

        Assert.Equal(HttpStatusCode.Forbidden, (await Post(stranger, "/api/portal/import", new { organizationId = root, html = Existing })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(owner, "/api/portal/import", new { organizationId = Guid.NewGuid(), html = Existing })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, "/api/portal/import", new { organizationId = root, html = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(owner, "/api/portal/import", new { organizationId = root, html = Existing, sampleUpn = "nobody@primer.si" })).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Post(owner, "/api/portal/import", new { organizationId = root, html = new string('a', 300_000) })).StatusCode);
    }

    [Fact]
    public async Task Another_sample_person_can_be_chosen()
    {
        var (owner, root) = await Setup();
        const string marko = "<p>Marko Kranjc</p><p>marko.kranjc@primer.si</p>";

        var imported = await Read<Imported>(await Post(owner, "/api/portal/import", new { organizationId = root, html = marko, sampleUpn = "marko.kranjc@primer.si" }));

        Assert.Equal("marko.kranjc@primer.si", imported.SampleUpn);
        Assert.Contains("{{ user.displayName }}", imported.Html);
        Assert.Contains("{{ user.mail }}", imported.Html);
    }

    [Theory]
    [InlineData("<p>x</p><script>alert(1)</script>", "<script>")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript: link")]
    [InlineData("<img src=\"https://a.si/l.png\" onerror=\"alert(1)\">", "onerror")]
    public async Task Saving_a_draft_rejects_dangerous_html_for_every_role(string html, string expected)
    {
        var (owner, root) = await Setup();
        var slug = $"varno-{Guid.NewGuid():N}"[..16];
        var templateId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/templates", new { slug, name = "Varnost" }))).Id;

        var response = await owner.PutAsJsonAsync($"/api/portal/templates/{templateId}",
            new { name = "Varnost", description = (string?)null, newHtml = html, newText = "x", replyHtml = (string?)null, replyText = (string?)null }, Json);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expected, body);

        // Enako velja za odgovor/posredovanje.
        var reply = await owner.PutAsJsonAsync($"/api/portal/templates/{templateId}",
            new { name = "Varnost", description = (string?)null, newHtml = "<p>ok</p>", newText = "x", replyHtml = html, replyText = "x" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, reply.StatusCode);
    }
}
