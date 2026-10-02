using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignetMail.Api.Tests;

/// <summary>Dodelitev podpisa skupinam in posameznim osebam (pravila in kampanje).</summary>
public sealed class AudienceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";
    private const string Spela = "spela.zupan@primer.si";
    private const string MarketingGroup = "00000000-0000-0000-0000-00000000a002";
    private const string FinanceGroup = "00000000-0000-0000-0000-00000000a003";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, Guid? ParentId);
    private sealed record Created(Guid Id);
    private sealed record Signature(string TemplateId, string Html);
    private sealed record Group(string Id, string Name);
    private sealed record GroupList(List<Group> Groups, string? Error);
    private sealed record RuleItem(Guid Id, List<string> People, List<Group> Groups);
    private sealed record AuditItem(string Action, string Summary);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, string url, object? body = null) => client.PostAsJsonAsync(url, body ?? new { }, Json);

    private async Task<(HttpClient Owner, Guid Root, Guid TemplateId, string Slug)> PublishedTemplateAsync()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        var slug = $"skupina-{Guid.NewGuid():N}"[..20];
        var templateId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/templates", new { slug, name = slug }))).Id;
        Assert.True((await owner.PutAsJsonAsync($"/api/portal/templates/{templateId}",
            new { name = slug, description = (string?)null, newHtml = "<b>{{ user.displayName }}</b>", newText = "x", replyHtml = (string?)null, replyText = (string?)null }, Json)).IsSuccessStatusCode);
        Assert.True((await Post(owner, $"/api/portal/templates/{templateId}/publish")).IsSuccessStatusCode);
        return (owner, root, templateId, slug);
    }

    private async Task<string> SignatureOf(string upn) =>
        (await Read<Signature>(await (await factory.CreateUserClientAsync(upn)).GetAsync("/api/v1/signature"))).TemplateId;

    [Fact]
    public async Task Group_members_get_the_signature_and_others_do_not()
    {
        var (owner, root, templateId, slug) = await PublishedTemplateAsync();
        var ruleId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/rules",
            new { templateId, priority = 1, groups = new[] { new { id = MarketingGroup, name = "Marketing" } } }))).Id;
        try
        {
            Assert.Equal(slug, await SignatureOf(Marko));
            Assert.Equal(slug, await SignatureOf(Spela));
            Assert.Equal("default", await SignatureOf(Owner));

            var rule = (await Read<List<RuleItem>>(await owner.GetAsync("/api/portal/rules"))).Single(r => r.Id == ruleId);
            Assert.Equal(MarketingGroup, Assert.Single(rule.Groups).Id);

            var audit = await Read<List<AuditItem>>(await owner.GetAsync($"/api/portal/audit?organizationId={root}&take=200"));
            Assert.Contains(audit, a => a.Action == "rule.create" && a.Summary.Contains("for 1 group"));
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/rules/{ruleId}");
        }
    }

    [Fact]
    public async Task People_and_groups_are_alternatives_and_both_narrow_the_other_criteria()
    {
        var (owner, root, templateId, slug) = await PublishedTemplateAsync();
        // Ana je imenovana osebno, Špela prek skupine Računovodstvo; Marko ni v nobeni od teh.
        var ruleId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/rules",
            new { templateId, priority = 1, people = new[] { Owner.ToUpperInvariant() }, groups = new[] { new { id = FinanceGroup, name = "Računovodstvo" } } }))).Id;
        try
        {
            Assert.Equal(slug, await SignatureOf(Owner));
            Assert.Equal(slug, await SignatureOf(Spela));
            Assert.Equal("default", await SignatureOf(Marko));

            // Skupaj z drugim kriterijem velja IN: Špela je v skupini, vendar ne konča na @drugo.si.
            var narrowed = await owner.PutAsJsonAsync($"/api/portal/rules/{ruleId}",
                new { templateId, priority = 1, upnSuffix = "@drugo.si", groups = new[] { new { id = FinanceGroup, name = "Računovodstvo" } } }, Json);
            Assert.Equal(HttpStatusCode.NoContent, narrowed.StatusCode);
            Assert.Equal("default", await SignatureOf(Spela));
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/rules/{ruleId}");
        }
    }

    [Fact]
    public async Task Invalid_people_and_groups_are_rejected()
    {
        var (owner, root, templateId, _) = await PublishedTemplateAsync();
        var url = $"/api/portal/organizations/{root}/rules";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, url, new { templateId, groups = new[] { new { id = "ni-guid", name = "x" } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, url, new { templateId, people = new[] { "brez-afne" } })).StatusCode);
    }

    [Fact]
    public async Task Group_picker_lists_directory_groups()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var all = await Read<GroupList>(await owner.GetAsync("/api/portal/directory/groups"));
        Assert.Null(all.Error);
        Assert.Contains(all.Groups, g => g.Id == MarketingGroup && g.Name == "Marketing");

        var found = await Read<GroupList>(await owner.GetAsync("/api/portal/directory/groups?q=market"));
        Assert.Single(found.Groups);
    }
}
