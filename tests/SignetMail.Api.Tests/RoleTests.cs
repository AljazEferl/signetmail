using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using SignetMail.Api.Portal;

namespace SignetMail.Api.Tests;

/// <summary>Vloge v praksi: Editor mape pripravi kampanjo, Admin jo potrdi; vloga, dodeljena Entra skupini, velja za člane.</summary>
public sealed class RoleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";
    private const string Group = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, Guid? ParentId, string Role);
    private sealed record Created(Guid Id);
    private sealed record Signature(string Html);
    private sealed record CampaignItem(Guid Id, string State, bool CanApprove, bool CanDelete, bool CanEdit);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static object Campaign(string name) => new
    {
        name,
        bannerUrl = "https://primer.si/banner.png",
        targetUrl = "https://primer.si/akcija",
        altText = "Akcija",
        upnSuffix = Marko,
    };

    private static async Task<string> StateOf(HttpClient client, Guid id) =>
        (await Read<List<CampaignItem>>(await client.GetAsync("/api/portal/campaigns"))).Single(c => c.Id == id).State;

    [Fact]
    public async Task Editor_prepares_a_campaign_and_it_goes_live_only_after_an_admin_approves_it()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var marko = await factory.CreateUserClientAsync(Marko);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;

        var grant = await Read<Created>(await owner.PostAsJsonAsync("/api/portal/access",
            new { principal = Marko, role = "Editor", scopeType = "Organization", scopeId = root }, Json));
        try
        {
            var id = (await Read<Created>(await marko.PostAsJsonAsync($"/api/portal/organizations/{root}/campaigns", Campaign("Marketing jesen"), Json))).Id;

            // Editorjeva kampanja čaka: je vidna, a ni med podpisi, in je Editor ne more potrditi.
            Assert.Equal("Pending", await StateOf(marko, id));
            Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);
            Assert.Equal(HttpStatusCode.Forbidden, (await marko.PostAsync($"/api/portal/campaigns/{id}/approve", null)).StatusCode);
            var asEditor = (await Read<List<CampaignItem>>(await marko.GetAsync("/api/portal/campaigns"))).Single(c => c.Id == id);
            Assert.True(asEditor.CanEdit);
            Assert.True(asEditor.CanDelete);
            Assert.False(asEditor.CanApprove);

            // Admin (Owner) potrdi in kampanja steče.
            Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/portal/campaigns/{id}/approve", null)).StatusCode);
            Assert.Equal("Active", await StateOf(owner, id));
            Assert.Contains($"/c/{id}", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

            // Potrjene kampanje Editor ne more izbrisati; vsaka njegova sprememba pa potrditev razveljavi.
            Assert.Equal(HttpStatusCode.Forbidden, (await marko.DeleteAsync($"/api/portal/campaigns/{id}")).StatusCode);
            var edit = await marko.PutAsJsonAsync($"/api/portal/campaigns/{id}", Campaign("Marketing jesen 2"), Json);
            Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);
            Assert.Equal("Pending", await StateOf(owner, id));
            Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

            // Čakajočo kampanjo lahko Editor izbriše; Admin pa jo ob ponovni objavi spet potrdi.
            Assert.Equal(HttpStatusCode.NoContent, (await marko.DeleteAsync($"/api/portal/campaigns/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/portal/campaigns/{id}/approve", null)).StatusCode);
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/access/{grant.Id}");
        }

        // Brez vloge Marko spet ne more ničesar.
        Assert.Equal(HttpStatusCode.Forbidden, (await marko.PostAsJsonAsync($"/api/portal/organizations/{root}/campaigns", Campaign("x"), Json)).StatusCode);
    }

    [Fact]
    public async Task Admin_created_campaigns_are_approved_at_once()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        var id = (await Read<Created>(await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/campaigns", Campaign("Adminova"), Json))).Id;
        try
        {
            Assert.Equal("Active", await StateOf(owner, id));
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/campaigns/{id}");
        }
    }

    [Fact]
    public async Task A_role_granted_to_an_entra_group_applies_to_its_members_only()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        var grant = await Read<Created>(await owner.PostAsJsonAsync("/api/portal/access",
            new { principal = Group.ToUpperInvariant(), role = "Editor", scopeType = "Organization", scopeId = root, displayName = "Marketing (skupina)" }, Json));
        try
        {
            var member = await factory.CreateUserClientAsync(Marko);
            member.DefaultRequestHeaders.Add("X-SignetMail-Dev-Groups", $"11111111-1111-1111-1111-111111111111, {Group}");
            var outsider = await factory.CreateUserClientAsync(Marko);

            Assert.Equal("Editor", (await Read<List<Org>>(await member.GetAsync("/api/portal/organizations"))).Single(o => o.Id == root).Role);
            Assert.Empty(await Read<List<Org>>(await outsider.GetAsync("/api/portal/organizations")));
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/access/{grant.Id}");
        }
    }

    [Fact]
    public void Group_ids_and_the_overage_marker_are_read_from_the_token()
    {
        var oid = "11111111-2222-3333-4444-555555555555";
        var identity = new ClaimsIdentity(
        [
            new Claim("preferred_username", "Ana@Primer.si"),
            new Claim("oid", oid),
            new Claim("groups", Group.ToUpperInvariant()),
            new Claim("groups", "ni-guid"),
        ], "test");

        var user = PortalUser.From(new ClaimsPrincipal(identity))!;
        Assert.True(user.PrincipalKeys.SequenceEqual(new[] { "ana@primer.si", oid, Group }));
        Assert.False(user.GroupsOverage);

        var overage = PortalUser.From(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("preferred_username", "ana@primer.si"), new Claim("_claim_names", "{\"groups\":\"src1\"}")], "test")))!;
        Assert.True(overage.GroupsOverage);
    }
}
