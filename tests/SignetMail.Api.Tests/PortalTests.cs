using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignetMail.Api.Tests;

/// <summary>
/// Portal od konca do konca v TestServerju. Lastnik je ana.novak@primer.si (appsettings.Development.json),
/// ostali uporabniki dobijo dostope med testom. Vsak test uporablja svoje slug-e, zato so neodvisni.
/// </summary>
public sealed class PortalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";
    private const string Spela = "spela.zupan@primer.si";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, string Slug, string Name, Guid? ParentId, Dictionary<string, string> EffectiveFields, string Role);
    private sealed record Created(Guid Id);
    private sealed record TemplateSummary(Guid Id, string Slug, string Name, string Status, int? PublishedVersion, bool HasUnpublishedChanges, bool ReviewRequested, string Role);
    private sealed record Template(TemplateSummary Summary, string NewHtml, string NewText, string? ReplyHtml, string? ReplyText);
    private sealed record VersionItem(int Version, string? Comment, bool IsLive);
    private sealed record Me(string Upn, bool IsOwner, bool HasAnyAccess);
    private sealed record Preview(string Html, string Text, string Hash, string UserUpn, string OrganizationName);
    private sealed record Signature(string TemplateId, string Html);
    private sealed record Resolved(string? TemplateSlug, string? OrganizationSlug, string? Message, int? RulePriority = null);
    private sealed record AuditEntry(string Actor, string Action, string Summary);

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..20];

    private async Task<HttpClient> As(string upn) => await factory.CreateUserClientAsync(upn);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, string url, object? body = null) =>
        client.PostAsJsonAsync(url, body ?? new { }, Json);

    private async Task<Guid> RootId(HttpClient owner) =>
        (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;

    private async Task<Guid> CreateOrganization(HttpClient client, Guid parentId, string slug, Dictionary<string, string>? fields = null) =>
        (await Read<Created>(await Post(client, "/api/portal/organizations", new { name = slug.ToUpperInvariant(), slug, parentId, fields }))).Id;

    private async Task<Guid> CreateTemplate(HttpClient client, Guid organizationId, string slug) =>
        (await Read<Created>(await Post(client, $"/api/portal/organizations/{organizationId}/templates", new { slug, name = slug }))).Id;

    private static Task<HttpResponseMessage> Grant(HttpClient client, string principal, string role, string scopeType, Guid? scopeId) =>
        Post(client, "/api/portal/access", new { principal, role, scopeType, scopeId });

    private static Task<HttpResponseMessage> SaveDraft(HttpClient client, Guid templateId, string html, string text = "{{ user.displayName }}") =>
        client.PutAsJsonAsync($"/api/portal/templates/{templateId}", new { name = "Uredil test", description = (string?)null, newHtml = html, newText = text, replyHtml = (string?)null, replyText = (string?)null }, Json);

    // ------------------------------------------------------------------ osnove

    [Fact]
    public async Task Configured_owner_is_owner_and_sees_seeded_organizations()
    {
        var owner = await As(Owner);

        var me = await Read<Me>(await owner.GetAsync("/api/portal/me"));
        var organizations = await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"));

        Assert.True(me.IsOwner);
        Assert.Contains(organizations, o => o.Slug == "default" && o.ParentId is null);
        var energy = organizations.Single(o => o.Slug == "primer-energija");
        Assert.Equal("Primer Energija d.o.o.", energy.EffectiveFields["name"]);
        Assert.Equal("Tržaška cesta 1, 1000 Ljubljana", energy.EffectiveFields["address"]);
    }

    [Fact]
    public async Task Person_without_roles_sees_nothing_and_cannot_change_anything()
    {
        var stranger = await As("nihce@primer.si");

        var me = await Read<Me>(await stranger.GetAsync("/api/portal/me"));
        var organizations = await Read<List<Org>>(await stranger.GetAsync("/api/portal/organizations"));
        var create = await Post(stranger, "/api/portal/organizations", new { name = "X", slug = Unique("x") });
        var rules = await Read<List<JsonElement>>(await stranger.GetAsync("/api/portal/rules"));

        Assert.False(me.HasAnyAccess);
        Assert.Empty(organizations);
        Assert.Empty(rules);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync("/api/portal/directory/users")).StatusCode);
    }

    [Fact]
    public async Task Portal_requires_authentication()
    {
        var anonymous = await factory.CreateReadyClientAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/portal/me")).StatusCode);
    }

    // ------------------------------------------------------------------ vloge in dedovanje

    [Fact]
    public async Task Organization_admin_manages_own_subtree_only()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var company = await CreateOrganization(owner, root, Unique("acme"));
        var sibling = await CreateOrganization(owner, root, Unique("tex"));
        Assert.True((await Grant(owner, Marko, "Admin", "Organization", company)).IsSuccessStatusCode);

        var marko = await As(Marko);
        var visible = await Read<List<Org>>(await marko.GetAsync("/api/portal/organizations"));

        // Vidi svojo družbo (Admin) in koren samo za navigacijo (brez vloge), sestrske ne.
        Assert.Equal("Admin", visible.Single(o => o.Id == company).Role);
        Assert.Equal("None", visible.Single(o => o.Id == root).Role);
        Assert.DoesNotContain(visible, o => o.Id == sibling);

        // V svoji družbi lahko ustvari hčerinsko organizacijo in podpis; nad njo ne.
        var unit = await CreateOrganization(marko, company, Unique("acme-unit"));
        Assert.NotEqual(Guid.Empty, await CreateTemplate(marko, unit, Unique("tpl")));
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(marko, $"/api/portal/organizations/{sibling}/templates", new { slug = Unique("no"), name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(marko, $"/api/portal/organizations/{root}/templates", new { slug = Unique("no"), name = "x" })).StatusCode);

        // Dostope deli v svoji družbi, a ne more podeliti lastnika ali posegati višje.
        Assert.True((await Grant(marko, Spela, "Viewer", "Organization", unit)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Grant(marko, Spela, "Owner", "Organization", company)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Grant(marko, Spela, "Owner", "Global", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Grant(marko, Spela, "Admin", "Organization", root)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await marko.GetAsync($"/api/portal/audit?organizationId={root}")).StatusCode);
    }

    [Fact]
    public async Task Organization_cannot_be_moved_under_its_own_descendant()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var parent = await CreateOrganization(owner, root, Unique("p"));
        var child = await CreateOrganization(owner, parent, Unique("c"));

        var response = await owner.PutAsJsonAsync($"/api/portal/organizations/{parent}", new { name = "P", parentId = child }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ------------------------------------------------------------------ potek dela s podpisom

    [Fact]
    public async Task Editor_edits_and_submits_admin_publishes_and_users_get_only_published_version()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var company = await CreateOrganization(owner, root, Unique("wf"), new() { ["name"] = "Delovni tok d.o.o." });
        var templateId = await CreateTemplate(owner, company, Unique("wf-tpl"));
        await Grant(owner, Marko, "Admin", "Organization", company);
        await Grant(owner, Spela, "Editor", "Template", templateId);

        var spela = await As(Spela);
        var marko = await As(Marko);

        // Urednica: shrani osnutek, ne sme objaviti, pošlje v pregled.
        Assert.True((await SaveDraft(spela, templateId, "<b>V1 {{ user.displayName }} · {{ org.name }}</b>")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(spela, $"/api/portal/templates/{templateId}/publish")).StatusCode);
        var submitted = await Read<TemplateSummary>(await Post(spela, $"/api/portal/templates/{templateId}/submit"));
        Assert.True(submitted.ReviewRequested);

        // Admin objavi verzijo 1.
        var published = await Read<TemplateSummary>(await Post(marko, $"/api/portal/templates/{templateId}/publish", new { comment = "Prva verzija" }));
        Assert.Equal("Live", published.Status);
        Assert.Equal(1, published.PublishedVersion);
        Assert.False(published.ReviewRequested);

        // Pravilo samo za Marka (UPN), najvišja prioriteta → Marko takoj dobi novi podpis.
        var rule = await Read<Created>(await Post(marko, $"/api/portal/organizations/{company}/rules", new { templateId, priority = 1, upnSuffix = Marko }));
        var signature = await Read<Signature>(await marko.GetAsync("/api/v1/signature?kind=new"));
        Assert.Contains("V1 Marko Kranjc · Delovni tok d.o.o.", signature.Html);

        // Nov osnutek ne vpliva na uporabnike, dokler ni objavljen.
        await SaveDraft(spela, templateId, "<b>V2 {{ user.displayName }}</b>");
        Assert.Contains("V1 Marko Kranjc", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);
        await Post(marko, $"/api/portal/templates/{templateId}/publish");
        Assert.Contains("V2 Marko Kranjc", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

        // Povrnitev verzije 1 v osnutek in ponovna objava (verzija 3).
        await Post(spela, $"/api/portal/templates/{templateId}/versions/1/restore");
        await Post(marko, $"/api/portal/templates/{templateId}/publish", new { comment = "Nazaj na V1" });
        var versions = await Read<List<VersionItem>>(await spela.GetAsync($"/api/portal/templates/{templateId}/versions"));
        Assert.Equal(new[] { 3, 2, 1 }, versions.Select(v => v.Version));
        Assert.True(versions[0].IsLive);
        Assert.Contains("V1 Marko Kranjc", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

        // Izklop: pravilo se preskoči, Marko dobi naslednji ujemajoči podpis (privzetega).
        await Post(marko, $"/api/portal/templates/{templateId}/disable");
        Assert.Equal("default", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).TemplateId);

        // Pospravi: podpisa s pravilom ni mogoče izbrisati; po odstranitvi pravila pa.
        Assert.Equal(HttpStatusCode.Conflict, (await marko.DeleteAsync($"/api/portal/templates/{templateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await marko.DeleteAsync($"/api/portal/rules/{rule.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await marko.DeleteAsync($"/api/portal/templates/{templateId}")).StatusCode);

        // Vse je v revizijski sledi.
        var audit = await Read<List<AuditEntry>>(await marko.GetAsync($"/api/portal/audit?organizationId={company}"));
        Assert.Contains(audit, a => a.Action == "template.publish" && a.Actor == Marko && a.Summary.Contains("Nazaj na V1"));
        Assert.Contains(audit, a => a.Action == "template.submit" && a.Actor == Spela);
    }

    [Fact]
    public async Task Template_scoped_editor_cannot_touch_other_templates_or_rules()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var company = await CreateOrganization(owner, root, Unique("iso"));
        var mine = await CreateTemplate(owner, company, Unique("mine"));
        var other = await CreateTemplate(owner, company, Unique("other"));
        await Grant(owner, Spela, "Editor", "Template", mine);

        var spela = await As(Spela);
        var listed = await Read<List<TemplateSummary>>(await spela.GetAsync($"/api/portal/organizations/{company}/templates"));

        Assert.Equal(new[] { mine }, listed.Select(t => t.Id));
        Assert.Equal(HttpStatusCode.Forbidden, (await spela.GetAsync($"/api/portal/templates/{other}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveDraft(spela, other, "<b>x</b>")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(spela, $"/api/portal/organizations/{company}/rules", new { templateId = mine })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Grant(spela, "x@primer.si", "Viewer", "Template", mine)).StatusCode);
    }

    [Fact]
    public async Task Invalid_liquid_is_rejected_and_draft_is_unchanged()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var templateId = await CreateTemplate(owner, root, Unique("bad"));

        var response = await SaveDraft(owner, templateId, "{% if user.mail %}brez konca");
        var template = await Read<Template>(await owner.GetAsync($"/api/portal/templates/{templateId}"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("brez konca", template.NewHtml);
    }

    [Fact]
    public async Task Preview_renders_draft_for_chosen_person_with_inherited_organization_fields()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var company = await CreateOrganization(owner, root, Unique("prev"), new() { ["name"] = "Predogled d.o.o." });
        var templateId = await CreateTemplate(owner, company, Unique("prev-tpl"));
        await SaveDraft(owner, templateId, "<b>{{ user.displayName }}</b> {{ org.name }} {{ org.address }}");

        var preview = await Read<Preview>(await Post(owner, $"/api/portal/templates/{templateId}/preview", new { upn = Marko, kind = "new", source = "draft" }));

        Assert.Contains("<b>Marko Kranjc</b> Predogled d.o.o. Obrežna ulica 170, 2000 Maribor", preview.Html);
        Assert.Equal(Marko, preview.UserUpn);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Post(owner, $"/api/portal/templates/{templateId}/preview", new { source = "live" })).StatusCode);
    }

    [Fact]
    public async Task Preview_can_hide_optional_fields_to_test_conditionals_and_inlines_css()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var templateId = await CreateTemplate(owner, root, Unique("minimal"));
        const string html = "<style>.t{color:#c00}</style><b class=\"t\">{{ user.displayName }}</b>{% if user.jobTitle %}<i>{{ user.jobTitle }}</i>{% endif %}";

        var full = await Read<Preview>(await Post(owner, $"/api/portal/templates/{templateId}/preview",
            new { upn = Marko, content = new { newHtml = html, newText = "x" } }));
        var minimal = await Read<Preview>(await Post(owner, $"/api/portal/templates/{templateId}/preview",
            new { upn = Marko, hideOptional = true, content = new { newHtml = html, newText = "x" } }));

        Assert.Contains("<i>Inženir informacijske infrastrukture</i>", full.Html);
        Assert.DoesNotContain("<i>", minimal.Html);
        Assert.Contains("<b class=\"t\" style=\"color: #c00;\">Marko Kranjc</b>", minimal.Html);
    }

    [Fact]
    public async Task Preview_of_unsaved_content_does_not_change_the_draft_and_reports_liquid_errors()
    {
        var owner = await As(Owner);
        var root = await RootId(owner);
        var templateId = await CreateTemplate(owner, root, Unique("live-edit"));

        var preview = await Read<Preview>(await Post(owner, $"/api/portal/templates/{templateId}/preview",
            new { upn = Marko, content = new { newHtml = "<i>{{ user.jobTitle }}</i>", newText = "x" } }));
        var broken = await Post(owner, $"/api/portal/templates/{templateId}/preview",
            new { content = new { newHtml = "{% if %}", newText = "x" } });
        var stored = await Read<Template>(await owner.GetAsync($"/api/portal/templates/{templateId}"));

        Assert.Equal("<i>Inženir informacijske infrastrukture</i>", preview.Html);
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.DoesNotContain("<i>", stored.NewHtml);
    }

    [Fact]
    public async Task Resolve_explains_which_signature_a_person_gets()
    {
        var owner = await As(Owner);

        var resolved = await Read<Resolved>(await owner.GetAsync("/api/portal/resolve?upn=ana.novak@primer.si"));

        Assert.Equal("default", resolved.TemplateSlug);
        Assert.Equal("default", resolved.OrganizationSlug);
        Assert.NotNull(resolved.RulePriority);
    }

    [Fact]
    public async Task Last_owner_cannot_be_removed()
    {
        var owner = await As(Owner);
        var owners = await Read<List<JsonElement>>(await owner.GetAsync("/api/portal/access?scopeType=Global"));
        var anaId = owners.Single(a => a.GetProperty("principal").GetString() == Owner).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/portal/access/{anaId}")).StatusCode);
    }

    [Fact]
    public async Task Portal_config_reports_dev_login_in_development()
    {
        var client = await factory.CreateReadyClientAsync();

        using var config = JsonDocument.Parse(await client.GetStringAsync("/portal/config.json"));

        Assert.Equal("dev", config.RootElement.GetProperty("authMode").GetString());
        Assert.Equal("X-SignetMail-Dev-User", config.RootElement.GetProperty("devUserHeader").GetString());
    }
}
