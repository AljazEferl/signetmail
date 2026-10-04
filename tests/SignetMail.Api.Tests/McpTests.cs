using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SignetMail.Api.Tests;

/// <summary>Povezave (MCP): žetoni v portalu (samo Owner), strežnik /mcp z orodji samo za branje, preklic in potek žetonov.</summary>
public sealed class McpTests
{
    private const string Owner = "ana.novak@primer.si";
    private const string NoRole = "marko.kranjc@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record TokenInfo(Guid Id, string Name, string Prefix, DateTime? RevokedUtc, DateTime? LastUsedUtc);
    private sealed record Created(TokenInfo Token, string Secret, string Endpoint, string UrlWithToken);
    private sealed record Connections(bool Enabled, string Endpoint, List<TokenInfo> Tokens);

    private static async Task<Created> CreateToken(HttpClient owner, string name = "Test", int? days = null)
    {
        using var response = await owner.PostAsJsonAsync("/api/portal/connections/tokens", new { name, expiresInDays = days }, Json);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonSerializer.Deserialize<Created>(body, Json)!;
    }

    private static async Task<(HttpStatusCode Status, JsonNode? Body)> Rpc(
        HttpClient client, string url, object message, string? bearer = null, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(message, Json), Encoding.UTF8, "application/json"),
        };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
    }

    private static object Call(string method, object? parameters = null, int id = 1) => new { jsonrpc = "2.0", id, method, @params = parameters };

    private static async Task<JsonNode> Ok(HttpClient client, string secret, string method, object? parameters = null)
    {
        var (status, body) = await Rpc(client, "/mcp", Call(method, parameters), secret);
        Assert.Equal(HttpStatusCode.OK, status);
        return body!;
    }

    private static string ToolText(JsonNode reply) => reply["result"]!["content"]![0]!["text"]!.GetValue<string>();

    [Fact]
    public async Task Only_an_owner_can_manage_tokens_and_the_secret_is_shown_once()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var other = await factory.CreateUserClientAsync(NoRole);

        using (var list = await other.GetAsync("/api/portal/connections")) Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        using (var create = await other.PostAsJsonAsync("/api/portal/connections/tokens", new { name = "x" }, Json)) Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

        var created = await CreateToken(owner, "Claude Code");
        Assert.StartsWith("smt_", created.Secret);
        Assert.EndsWith("/mcp", created.Endpoint);
        Assert.Equal($"{created.Endpoint}/{created.Secret}", created.UrlWithToken);

        using var response = await owner.GetAsync("/api/portal/connections");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(created.Secret, raw);
        var connections = JsonSerializer.Deserialize<Connections>(raw, Json)!;
        Assert.True(connections.Enabled);
        Assert.Contains(connections.Tokens, t => t.Name == "Claude Code" && t.Prefix == created.Secret[..8]);

        using var audit = await owner.GetAsync("/api/portal/audit");
        var auditText = await audit.Content.ReadAsStringAsync();
        Assert.Contains("connection.create", auditText);
        Assert.DoesNotContain(created.Secret, auditText);
    }

    [Fact]
    public async Task Token_name_and_expiry_are_validated()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);

        using var noName = await owner.PostAsJsonAsync("/api/portal/connections/tokens", new { name = " " }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, noName.StatusCode);
        using var badDays = await owner.PostAsJsonAsync("/api/portal/connections/tokens", new { name = "x", expiresInDays = 0 }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, badDays.StatusCode);
    }

    [Fact]
    public async Task Mcp_requires_a_valid_token()
    {
        using var factory = new ApiFactory();
        var client = await factory.CreateReadyClientAsync();

        var (none, _) = await Rpc(client, "/mcp", Call("ping"));
        Assert.Equal(HttpStatusCode.Unauthorized, none);

        var (wrong, _) = await Rpc(client, "/mcp", Call("ping"), "smt_not-a-real-token");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong);

        var (viaUrl, _) = await Rpc(client, "/mcp/smt_not-a-real-token", Call("ping"));
        Assert.Equal(HttpStatusCode.Unauthorized, viaUrl);
    }

    [Fact]
    public async Task Initialize_and_list_tools_follow_the_protocol_and_every_tool_is_read_only()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var secret = (await CreateToken(owner)).Secret;

        var init = await Ok(client, secret, "initialize", new { protocolVersion = "2025-03-26", capabilities = new { }, clientInfo = new { name = "test", version = "1" } });
        Assert.Equal("2025-03-26", init["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("signetmail", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.NotNull(init["result"]!["capabilities"]!["tools"]);

        var unknownVersion = await Ok(client, secret, "initialize", new { protocolVersion = "1999-01-01" });
        Assert.Equal("2025-06-18", unknownVersion["result"]!["protocolVersion"]!.GetValue<string>());

        var list = await Ok(client, secret, "tools/list");
        var tools = list["result"]!["tools"]!.AsArray();
        var names = tools.Select(t => t!["name"]!.GetValue<string>()).ToList();
        foreach (var expected in new[] { "list_organizations", "list_signatures", "get_signature", "list_rules", "list_campaigns", "search_users", "preview_signature", "get_audit_log", "get_license_status" })
        {
            Assert.Contains(expected, names);
        }

        Assert.All(tools, t =>
        {
            Assert.True(t!["annotations"]!["readOnlyHint"]!.GetValue<bool>());
            Assert.Equal("object", t["inputSchema"]!["type"]!.GetValue<string>());
        });
    }

    [Fact]
    public async Task Tools_return_portal_data()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var secret = (await CreateToken(owner)).Secret;

        var organizations = await Ok(client, secret, "tools/call", new { name = "list_organizations", arguments = new { } });
        Assert.False(organizations["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("primer", ToolText(organizations), StringComparison.OrdinalIgnoreCase);

        var rules = await Ok(client, secret, "tools/call", new { name = "list_rules" });
        Assert.False(rules["result"]!["isError"]!.GetValue<bool>());
        Assert.StartsWith("[", ToolText(rules));

        var users = await Ok(client, secret, "tools/call", new { name = "search_users", arguments = new { query = "novak" } });
        Assert.Contains(Owner, ToolText(users));

        var preview = await Ok(client, secret, "tools/call", new { name = "preview_signature", arguments = new { upn = Owner } });
        Assert.False(preview["result"]!["isError"]!.GetValue<bool>(), ToolText(preview));
        Assert.Contains("Novak", ToolText(preview));

        var license = await Ok(client, secret, "tools/call", new { name = "get_license_status" });
        Assert.Contains("maxUsers", ToolText(license));

        var audit = await Ok(client, secret, "tools/call", new { name = "get_audit_log", arguments = new { action = "connection" } });
        Assert.Contains("connection.create", ToolText(audit));
        Assert.DoesNotContain(secret, ToolText(audit));
    }

    [Fact]
    public async Task Bad_tool_input_is_a_tool_error_and_protocol_mistakes_are_json_rpc_errors()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var secret = (await CreateToken(owner)).Secret;

        var missing = await Ok(client, secret, "tools/call", new { name = "preview_signature", arguments = new { upn = "nobody@nowhere.example" } });
        Assert.True(missing["result"]!["isError"]!.GetValue<bool>());

        var unknownTool = await Ok(client, secret, "tools/call", new { name = "delete_everything" });
        Assert.Equal(-32602, unknownTool["error"]!["code"]!.GetValue<int>());

        var unknownMethod = await Ok(client, secret, "resources/list");
        Assert.Equal(-32601, unknownMethod["error"]!["code"]!.GetValue<int>());

        var (status, body) = await Rpc(client, "/mcp", Call("ping", id: 7), secret);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(7, body!["id"]!.GetValue<int>());

        using var broken = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{not json", Encoding.UTF8, "application/json") };
        broken.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var brokenResponse = await client.SendAsync(broken);
        Assert.Equal(HttpStatusCode.BadRequest, brokenResponse.StatusCode);
        Assert.Contains("-32700", await brokenResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Notifications_get_202_and_other_http_methods_are_not_allowed()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var secret = (await CreateToken(owner)).Secret;

        var (status, body) = await Rpc(client, "/mcp", new { jsonrpc = "2.0", method = "notifications/initialized" }, secret);
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Null(body);

        using var get = await client.GetAsync("/mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        using var delete = await client.DeleteAsync("/mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, delete.StatusCode);
    }

    [Fact]
    public async Task Token_in_the_url_works_for_clients_that_cannot_send_headers()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var created = await CreateToken(owner);

        var (status, body) = await Rpc(client, new Uri(created.UrlWithToken).AbsolutePath, Call("ping"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotNull(body!["result"]);
    }

    [Fact]
    public async Task Revoked_and_expired_tokens_stop_working()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();

        var revoked = await CreateToken(owner, "revoke me");
        var (before, _) = await Rpc(client, "/mcp", Call("ping"), revoked.Secret);
        Assert.Equal(HttpStatusCode.OK, before);
        using (var delete = await owner.DeleteAsync($"/api/portal/connections/tokens/{revoked.Token.Id}")) Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        var (after, _) = await Rpc(client, "/mcp", Call("ping"), revoked.Secret);
        Assert.Equal(HttpStatusCode.Unauthorized, after);

        var shortLived = await CreateToken(owner, "one day", days: 1);
        var (fresh, _) = await Rpc(client, "/mcp", Call("ping"), shortLived.Secret);
        Assert.Equal(HttpStatusCode.OK, fresh);
        factory.Clock.Pinned = DateTimeOffset.UtcNow.AddDays(2);
        var (expired, _) = await Rpc(client, "/mcp", Call("ping"), shortLived.Secret);
        Assert.Equal(HttpStatusCode.Unauthorized, expired);
    }

    [Fact]
    public async Task Requests_from_a_foreign_browser_origin_are_refused()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();
        var secret = (await CreateToken(owner)).Secret;

        var (foreign, _) = await Rpc(client, "/mcp", Call("ping"), secret, origin: "https://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, foreign);
    }

    [Fact]
    public async Task Switching_mcp_off_removes_the_endpoint()
    {
        using var factory = new ApiFactory { Settings = { ["SignetMail:Mcp:Enabled"] = "false" } };
        var owner = await factory.CreateUserClientAsync(Owner);
        var client = await factory.CreateReadyClientAsync();

        var (status, _) = await Rpc(client, "/mcp", Call("ping"), "smt_whatever-token");
        Assert.Equal(HttpStatusCode.NotFound, status);
        using var create = await owner.PostAsJsonAsync("/api/portal/connections/tokens", new { name = "x" }, Json);
        Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
    }
}
