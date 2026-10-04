using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SignetMail.Api.Tests;

/// <summary>
/// Pisalna orodja MCP: AI pripravlja osnutke, vendar nič ne gre v živo brez ročne potrditve v portalu.
/// </summary>
public sealed class McpWriteTests
{
    private const string Owner = "ana.novak@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Created(string Secret);

    private static async Task<string> CreateToken(HttpClient owner, bool canWrite)
    {
        using var response = await owner.PostAsJsonAsync("/api/portal/connections/tokens", new { name = canWrite ? "writer" : "reader", canWrite }, Json);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonSerializer.Deserialize<Created>(body, Json)!.Secret;
    }

    private static async Task<JsonNode> Rpc(HttpClient client, string secret, string method, object? parameters = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters }, Json), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private static async Task<(bool IsError, string Text)> Tool(HttpClient client, string secret, string name, object? arguments = null)
    {
        var reply = await Rpc(client, secret, "tools/call", new { name, arguments = arguments ?? new { } });
        var result = reply["result"] ?? throw new Xunit.Sdk.XunitException(reply.ToJsonString());
        return (result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
    }

    private static async Task<string> FirstOrganization(HttpClient client, string secret)
    {
        var (_, text) = await Tool(client, secret, "list_organizations");
        return JsonNode.Parse(text)!.AsArray().First()!["slug"]!.GetValue<string>();
    }

    [Fact]
    public async Task Write_tools_are_only_offered_to_tokens_that_can_prepare_changes()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var reader = await CreateToken(owner, canWrite: false);
        var writer = await CreateToken(owner, canWrite: true);
        string[] write = ["save_signature_draft", "submit_signature_for_review", "save_campaign_draft", "propose_rule"];

        var readerTools = (await Rpc(client, reader, "tools/list"))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
        Assert.All(write, name => Assert.DoesNotContain(name, readerTools));
        Assert.Contains("preview_signature_draft", readerTools);

        var writerTools = (await Rpc(client, writer, "tools/list"))["result"]!["tools"]!.AsArray();
        foreach (var name in write)
        {
            var tool = writerTools.Single(t => t!["name"]!.GetValue<string>() == name)!;
            Assert.False(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        }

        var organization = await FirstOrganization(client, reader);
        var (isError, text) = await Tool(client, reader, "save_signature_draft", new { slug = "ro-attempt", organization, name = "No" });
        Assert.True(isError);
        Assert.Contains("read-only", text);
    }

    [Fact]
    public async Task A_signature_draft_can_be_prepared_and_submitted_but_never_goes_live()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var token = await CreateToken(owner, canWrite: true);
        var organization = await FirstOrganization(client, token);

        var (createError, createText) = await Tool(client, token, "save_signature_draft", new
        {
            slug = "mcp-draft",
            organization,
            name = "MCP draft",
            newHtml = "<p>{{ user.displayName }} mcp-marker</p>",
            newText = "{{ user.displayName }}",
        });
        Assert.False(createError, createText);
        var saved = JsonNode.Parse(createText)!;
        Assert.True(saved["created"]!.GetValue<bool>());
        Assert.Equal("Draft", saved["status"]!.GetValue<string>());
        Assert.True(saved["hasUnpublishedChanges"]!.GetValue<bool>());

        // Predogled osnutka deluje, objavljenega podpisa pa ni.
        var (previewError, previewText) = await Tool(client, token, "preview_signature_draft", new { slug = "mcp-draft", upn = Owner });
        Assert.False(previewError, previewText);
        Assert.Contains("mcp-marker", previewText);
        var (liveError, _) = await Tool(client, token, "preview_signature", new { upn = Owner, template = "mcp-draft" });
        Assert.True(liveError);

        // Nevarno vsebino zavrne isto preverjanje kot portal.
        var (unsafeError, unsafeText) = await Tool(client, token, "save_signature_draft", new { slug = "mcp-draft", newHtml = "<script>alert(1)</script>" });
        Assert.True(unsafeError);
        Assert.Contains("not allowed", unsafeText);

        // Urejanje obstoječega osnutka: izpuščena polja ostanejo.
        var (editError, editText) = await Tool(client, token, "save_signature_draft", new { slug = "mcp-draft", description = "edited via MCP" });
        Assert.False(editError, editText);
        var (_, afterEdit) = await Tool(client, token, "get_signature", new { slug = "mcp-draft" });
        Assert.Contains("mcp-marker", afterEdit);

        var (submitError, submitText) = await Tool(client, token, "submit_signature_for_review", new { slug = "mcp-draft" });
        Assert.False(submitError, submitText);
        Assert.True(JsonNode.Parse(submitText)!["reviewRequested"]!.GetValue<bool>());

        // Po vsem tem je podpis še vedno osnutek, ki ga lahko objavi samo človek v portalu.
        var (_, listText) = await Tool(client, token, "list_signatures");
        var entry = JsonNode.Parse(listText)!.AsArray().Single(s => s!["slug"]!.GetValue<string>() == "mcp-draft")!;
        Assert.Equal("Draft", entry["status"]!.GetValue<string>());
        Assert.Null(entry["publishedVersion"]);
        Assert.True(entry["reviewRequested"]!.GetValue<bool>());

        // Revizijska sled pove, da je spremembo pripravil žeton.
        var (_, audit) = await Tool(client, token, "get_audit_log", new { action = "template", limit = 10 });
        Assert.Contains("mcp:writer", audit);
    }

    [Fact]
    public async Task A_campaign_prepared_through_mcp_waits_for_an_admin_to_approve_it()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var token = await CreateToken(owner, canWrite: true);
        var organization = await FirstOrganization(client, token);

        var (badError, badText) = await Tool(client, token, "save_campaign_draft", new
        {
            organization, name = "Bad", bannerUrl = "http://insecure.example/b.png", targetUrl = "https://primer.si/a", altText = "Bad",
        });
        Assert.True(badError);
        Assert.Contains("https", badText);

        var (error, text) = await Tool(client, token, "save_campaign_draft", new
        {
            organization, name = "Jesenska akcija", bannerUrl = "https://primer.si/banner.png", targetUrl = "https://primer.si/akcija", altText = "Akcija",
        });
        Assert.False(error, text);
        var id = JsonNode.Parse(text)!["id"]!.GetValue<Guid>();
        Assert.Equal("PendingApproval", JsonNode.Parse(text)!["state"]!.GetValue<string>());

        async Task<string> State()
        {
            var (_, list) = await Tool(client, token, "list_campaigns");
            return JsonNode.Parse(list)!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "Jesenska akcija")!["state"]!.GetValue<string>();
        }

        Assert.Equal("PendingApproval", await State());

        // Spremeni se lahko, a ostane neodobrena.
        var (editError, editText) = await Tool(client, token, "save_campaign_draft", new { id, altText = "Nov opis" });
        Assert.False(editError, editText);
        Assert.Equal("PendingApproval", await State());

        // Šele človek v portalu jo odobri.
        using var approve = await owner.PostAsync($"/api/portal/campaigns/{id}/approve", null);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        Assert.Equal("Active", await State());
    }

    [Fact]
    public async Task A_proposed_rule_is_created_disabled()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var token = await CreateToken(owner, canWrite: true);
        var organization = await FirstOrganization(client, token);

        var (draftError, draftText) = await Tool(client, token, "save_signature_draft", new { slug = "for-rule", organization, name = "For rule" });
        Assert.False(draftError, draftText);

        var (error, text) = await Tool(client, token, "propose_rule", new { organization, signature = "for-rule", description = "proposed by AI", department = "Prodaja" });
        Assert.False(error, text);
        Assert.Equal("Disabled", JsonNode.Parse(text)!["state"]!.GetValue<string>());

        var (_, rules) = await Tool(client, token, "list_rules");
        var rule = JsonNode.Parse(rules)!.AsArray().Single(r => r!["signature"]?.GetValue<string>() == "for-rule")!;
        Assert.Equal("Disabled", rule["state"]!.GetValue<string>());

        var (unknownError, _) = await Tool(client, token, "propose_rule", new { organization, signature = "does-not-exist" });
        Assert.True(unknownError);
    }
}
