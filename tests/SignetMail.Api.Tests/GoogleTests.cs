using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SignetMail.Api.Auth;
using SignetMail.Api.Google;

namespace SignetMail.Api.Tests;

/// <summary>Google Workspace: imenik, skupine, potiskanje podpisov v Gmail in prijava. Vsi klici Google API-jev so lažni.</summary>
public sealed class GoogleTests
{
    private const string Owner = "ana.novak@primer.si";
    private const string Admin = "admin@primer.si";

    /// <summary>Lažni strežnik Google: žeton, Admin SDK in Gmail. Beleži zahteve.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string Body)> Requests { get; } = [];
        public List<string> Assertions { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                Requests.Add((request.Method, url, body));
            }

            if (url.StartsWith("https://oauth2.googleapis.com/token", StringComparison.Ordinal))
            {
                Assertions.Add(Uri.UnescapeDataString(body.Split('&').Single(p => p.StartsWith("assertion=", StringComparison.Ordinal))["assertion=".Length..]));
                return Json("""{"access_token":"tok","expires_in":3600}""");
            }

            if (url.Contains("/admin/directory/v1/users", StringComparison.Ordinal))
            {
                return url.Contains("pageToken=p2", StringComparison.Ordinal)
                    ? Json("""
                        {"users":[{"id":"u3","primaryEmail":"ziga@primer.si","name":{"fullName":"Žiga Zupan"},"suspended":true}]}
                        """)
                    : Json("""
                        {"nextPageToken":"p2","users":[
                          {"id":"u1","primaryEmail":"ana.novak@primer.si","name":{"givenName":"Ana","familyName":"Novak","fullName":"Ana Novak"},
                           "organizations":[{"title":"Svetovalka","department":"Prodaja","name":"Primer d.o.o.","primary":true}],
                           "phones":[{"type":"mobile","value":"+386 40 111 222"},{"type":"work","value":"+386 1 234 5678"}],
                           "customSchemas":{"Kadri":{"Interni_kod":"K-7"}}},
                          {"id":"u2","primaryEmail":"bor.kos@primer.si","name":{"fullName":"Bor Kos"}}]}
                        """);
            }

            if (url.Contains("/members", StringComparison.Ordinal))
            {
                return Json("""{"members":[{"id":"u1","type":"USER"},{"id":"g9","type":"GROUP"},{"id":"u2","type":"USER"}]}""");
            }

            if (url.Contains("/admin/directory/v1/groups", StringComparison.Ordinal))
            {
                return Json("""{"groups":[{"id":"g1","name":"Prodaja","email":"prodaja@primer.si"},{"id":"g2","email":"vodstvo@primer.si"}]}""");
            }

            if (request.Method == HttpMethod.Patch && url.StartsWith("https://gmail.googleapis.com/", StringComparison.Ordinal))
            {
                return url.Contains("bor.kos", StringComparison.Ordinal)
                    ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error":{"message":"Mail service not enabled"}}""") }
                    : Json("{}");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static string ServiceAccountJson(RSA rsa) =>
        new JsonObject
        {
            ["client_email"] = "sa@projekt.iam.gserviceaccount.com",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
        }.ToJsonString();

    private sealed class FixedClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static GoogleApi CreateApi(FakeGoogle fake, RSA rsa) =>
        new(new FixedClientFactory(fake),
            Options.Create(new SignetMailOptions { Google = new GoogleOptions { ServiceAccountKeyJson = ServiceAccountJson(rsa), AdminEmail = Admin } }),
            TimeProvider.System) { RetryDelay = TimeSpan.Zero };

    [Fact]
    public async Task Token_request_is_a_valid_signed_assertion_for_the_admin_and_the_scope()
    {
        using var rsa = RSA.Create(2048);
        var fake = new FakeGoogle();
        var api = CreateApi(fake, rsa);

        await api.GetAsync("https://admin.googleapis.com/admin/directory/v1/groups?customer=my_customer", GoogleApi.ScopeGroups, Admin, CancellationToken.None);
        await api.GetAsync("https://admin.googleapis.com/admin/directory/v1/groups?customer=my_customer", GoogleApi.ScopeGroups, Admin, CancellationToken.None);

        var jwt = Assert.Single(fake.Assertions); // drugi klic uporabi predpomnjen žeton
        var parts = jwt.Split('.');
        var payload = JsonNode.Parse(Convert.FromBase64String(Pad(parts[1])))!;
        Assert.Equal("sa@projekt.iam.gserviceaccount.com", payload["iss"]!.ToString());
        Assert.Equal(Admin, payload["sub"]!.ToString());
        Assert.Equal(GoogleApi.ScopeGroups, payload["scope"]!.ToString());
        Assert.Equal("https://oauth2.googleapis.com/token", payload["aud"]!.ToString());
        Assert.True(rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Convert.FromBase64String(Pad(parts[2])),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private static string Pad(string base64Url)
    {
        var s = base64Url.Replace('-', '+').Replace('_', '/');
        return s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
    }

    [Fact]
    public async Task Users_are_read_across_pages_mapped_and_suspended_accounts_are_skipped()
    {
        using var rsa = RSA.Create(2048);
        var users = await new GoogleUserSource(CreateApi(new FakeGoogle(), rsa)).LoadAllAsync(CancellationToken.None);

        Assert.Equal(new[] { "ana.novak@primer.si", "bor.kos@primer.si" }, users.Select(u => u.UserPrincipalName));
        var ana = users[0];
        Assert.Equal("u1", ana.Id);
        Assert.Equal("Ana Novak", ana.DisplayName);
        Assert.Equal("Svetovalka", ana.JobTitle);
        Assert.Equal("Prodaja", ana.Department);
        Assert.Equal("Primer d.o.o.", ana.CompanyName);
        Assert.Equal("+386 40 111 222", ana.MobilePhone);
        Assert.Equal("+386 1 234 5678", ana.BusinessPhone);
        Assert.Equal("K-7", ana.Extensions["kadri_interni_kod"]);
    }

    [Fact]
    public async Task Groups_and_user_members_are_read_and_nested_groups_are_not_treated_as_users()
    {
        using var rsa = RSA.Create(2048);
        var source = new GoogleGroupSource(CreateApi(new FakeGoogle(), rsa));

        var groups = await source.ListGroupsAsync(CancellationToken.None);
        Assert.Equal(new[] { "Prodaja", "vodstvo@primer.si" }, groups.Select(g => g.DisplayName));

        var memberships = await source.LoadMembershipsAsync(["g1"], CancellationToken.None);
        Assert.Equal(new[] { "u1", "u2" }, memberships["g1"]);
    }

    [Fact]
    public async Task Failed_token_exchange_gives_a_readable_error_without_secrets()
    {
        using var rsa = RSA.Create(2048);
        var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("""{"error":"unauthorized_client","error_description":"Client is unauthorized to retrieve access tokens using this method"}"""),
        });
        var api = new GoogleApi(new FixedClientFactory(handler),
            Options.Create(new SignetMailOptions { Google = new GoogleOptions { ServiceAccountKeyJson = ServiceAccountJson(rsa), AdminEmail = Admin } }), TimeProvider.System);

        var ex = await Assert.ThrowsAsync<GoogleApiException>(() => api.GetAsync("https://admin.googleapis.com/x", GoogleApi.ScopeUsers, Admin, CancellationToken.None));

        Assert.Contains("unauthorized_client", ex.Message);
        Assert.DoesNotContain("PRIVATE KEY", ex.Message);
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private static ApiFactory GoogleFactory(FakeGoogle fake, RSA rsa) => new()
    {
        GoogleHandler = fake,
        Settings = new()
        {
            ["SignetMail:Directory:Source"] = "Google",
            ["SignetMail:Google:ServiceAccountKeyJson"] = ServiceAccountJson(rsa),
            ["SignetMail:Google:AdminEmail"] = Admin,
            ["SignetMail:Google:PushSignatures"] = "false",
        },
    };

    [Fact]
    public async Task Push_sets_gmail_signatures_once_reports_failures_and_skips_unchanged()
    {
        using var rsa = RSA.Create(2048);
        var fake = new FakeGoogle();
        using var factory = GoogleFactory(fake, rsa);
        var owner = await factory.CreateUserClientAsync(Owner);

        using var first = await owner.PostAsync("/api/portal/google/push", null);
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.True(first.IsSuccessStatusCode, firstBody);
        var status = JsonNode.Parse(firstBody)!;
        Assert.Equal(1, status["pushed"]!.GetValue<int>());   // Ana
        Assert.Equal(1, status["failed"]!.GetValue<int>());   // Bor: Gmail 404
        Assert.Contains("bor.kos@primer.si", status["errors"]![0]!.ToString());

        var patch = fake.Requests.Single(r => r.Method == HttpMethod.Patch && r.Url.Contains("ana.novak", StringComparison.Ordinal));
        Assert.Contains("/users/ana.novak%40primer.si/settings/sendAs/ana.novak%40primer.si", patch.Url);
        Assert.Contains("Ana Novak", JsonNode.Parse(patch.Body)!["signature"]!.ToString());

        using var second = await owner.PostAsync("/api/portal/google/push", null);
        var again = JsonNode.Parse(await second.Content.ReadAsStringAsync())!;
        Assert.Equal(0, again["pushed"]!.GetValue<int>());
        Assert.Equal(1, again["unchanged"]!.GetValue<int>());
        Assert.Single(fake.Requests, r => r.Method == HttpMethod.Patch && r.Url.Contains("ana.novak", StringComparison.Ordinal));

        // "Povozi vse": pošlje tudi nespremenjene podpise (ročni popravki uporabnikov).
        using var forced = await owner.PostAsync("/api/portal/google/push?force=true", null);
        Assert.Equal(1, JsonNode.Parse(await forced.Content.ReadAsStringAsync())!["pushed"]!.GetValue<int>());
        Assert.Equal(2, fake.Requests.Count(r => r.Method == HttpMethod.Patch && r.Url.Contains("ana.novak", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Push_is_owner_only_and_unavailable_without_google()
    {
        using var rsa = RSA.Create(2048);
        using var google = GoogleFactory(new FakeGoogle(), rsa);
        var viewer = await google.CreateUserClientAsync("nepoznan@primer.si");
        using var forbidden = await viewer.PostAsync("/api/portal/google/push", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var sample = new ApiFactory();
        var owner = await sample.CreateUserClientAsync(Owner);
        using var unavailable = await owner.PostAsync("/api/portal/google/push", null);
        Assert.Equal(HttpStatusCode.BadRequest, unavailable.StatusCode);
        var status = JsonNode.Parse(await (await owner.GetAsync("/api/portal/google")).Content.ReadAsStringAsync())!;
        Assert.False(status["configured"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Portal_config_offers_google_sign_in_when_configured()
    {
        using var factory = new ApiFactory
        {
            Settings = new()
            {
                ["SignetMail:Google:ClientId"] = "123.apps.googleusercontent.com",
                ["SignetMail:Google:AllowedDomains:0"] = "primer.si",
            },
        };
        var client = factory.CreateClient();

        var config = JsonNode.Parse(await client.GetStringAsync("/portal/config.json"))!;

        Assert.Equal("google", config["authMode"]!.ToString());
        Assert.Equal("123.apps.googleusercontent.com", config["googleClientId"]!.ToString());
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));

    [Fact]
    public void Google_account_must_be_verified_and_from_an_allowed_domain()
    {
        string[] allowed = ["primer.si"];
        var ok = Principal(("email", "ana@primer.si"), ("email_verified", "true"), ("hd", "primer.si"));

        Assert.True(GoogleSignIn.IsAllowed(ok, allowed));
        Assert.True(GoogleSignIn.IsAllowed(Principal(("email", "Ana@Primer.si"), ("email_verified", "True"), ("hd", "PRIMER.si")), allowed));
        Assert.False(GoogleSignIn.IsAllowed(Principal(("email", "ana@primer.si"), ("email_verified", "false"), ("hd", "primer.si")), allowed));
        Assert.False(GoogleSignIn.IsAllowed(Principal(("email", "ana@gmail.com"), ("email_verified", "true")), allowed)); // brez hd = osebni račun
        Assert.False(GoogleSignIn.IsAllowed(Principal(("email", "ana@evil.si"), ("email_verified", "true"), ("hd", "primer.si")), allowed));
        Assert.False(GoogleSignIn.IsAllowed(Principal(("email", "ana@drugo.si"), ("email_verified", "true"), ("hd", "drugo.si")), allowed));
        Assert.False(GoogleSignIn.IsAllowed(ok, []));
    }

    [Theory]
    [InlineData("https://accounts.google.com", true)]
    [InlineData("accounts.google.com", true)]
    [InlineData("https://login.microsoftonline.com/x/v2.0", false)]
    public void Scheme_selection_recognises_google_tokens_by_issuer(string issuer, bool expected)
    {
        static string B64(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var token = $"{B64("""{"alg":"RS256"}""")}.{B64(JsonSerializer.Serialize(new { iss = issuer }))}.sig";

        Assert.Equal(expected, GoogleSignIn.LooksLikeGoogleToken("Bearer " + token));
        Assert.False(GoogleSignIn.LooksLikeGoogleToken("Bearer not-a-jwt"));
        Assert.False(GoogleSignIn.LooksLikeGoogleToken("Negotiate abc"));
    }
}
