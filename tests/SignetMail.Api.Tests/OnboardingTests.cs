using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Tests;

/// <summary>Večnajemniški način: vpis stranke, ločenost podatkov in zavrnitev neregistriranih/ustavljenih najemnikov.</summary>
public sealed class OnboardingTests
{
    private static ApiFactory MultiTenantFactory() => new() { Settings = new() { ["SignetMail:MultiTenant"] = "true" } };

    private static HttpClient Client(ApiFactory factory, string upn, string tid)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-SignetMail-Dev-User", upn);
        client.DefaultRequestHeaders.Add("X-SignetMail-Dev-Tenant", tid);
        return client;
    }

    [Fact]
    public async Task Unregistered_tenant_must_register_before_using_the_portal()
    {
        using var factory = MultiTenantFactory();
        await factory.CreateReadyClientAsync();
        var tid = Guid.NewGuid().ToString();
        var boss = Client(factory, "boss@acme.example", tid);

        var status = JsonNode.Parse(await boss.GetStringAsync("/api/onboarding/status"))!;
        Assert.False(status["registered"]!.GetValue<bool>());

        using var blocked = await boss.GetAsync("/api/portal/me");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("tenant_not_registered", await blocked.Content.ReadAsStringAsync());

        using var registered = await boss.PostAsJsonAsync("/api/onboarding/register", new { companyName = "Acme d.o.o." });
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);

        using var me = await boss.GetAsync("/api/portal/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var organizations = JsonNode.Parse(await boss.GetStringAsync("/api/portal/organizations"))!.AsArray();
        Assert.Equal("Acme d.o.o.", organizations.Single()!["name"]!.GetValue<string>());

        // Drug uporabnik iste organizacije ne more znova vpisati organizacije.
        using var again = await Client(factory, "other@acme.example", tid).PostAsJsonAsync("/api/onboarding/register", new { companyName = "X" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Tenants_do_not_see_each_others_data()
    {
        using var factory = MultiTenantFactory();
        await factory.CreateReadyClientAsync();
        var a = Client(factory, "a@a.example", Guid.NewGuid().ToString());
        var b = Client(factory, "b@b.example", Guid.NewGuid().ToString());
        (await a.PostAsJsonAsync("/api/onboarding/register", new { companyName = "Alfa" })).EnsureSuccessStatusCode();
        (await b.PostAsJsonAsync("/api/onboarding/register", new { companyName = "Beta" })).EnsureSuccessStatusCode();

        var forA = JsonNode.Parse(await a.GetStringAsync("/api/portal/organizations"))!.AsArray();
        var forB = JsonNode.Parse(await b.GetStringAsync("/api/portal/organizations"))!.AsArray();
        Assert.Equal("Alfa", forA.Single()!["name"]!.GetValue<string>());
        Assert.Equal("Beta", forB.Single()!["name"]!.GetValue<string>());
        Assert.NotEqual(forA.Single()!["id"]!.GetValue<string>(), forB.Single()!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Suspended_tenant_is_locked_out()
    {
        using var factory = MultiTenantFactory();
        await factory.CreateReadyClientAsync();
        var tid = Guid.NewGuid().ToString();
        var client = Client(factory, "boss@gama.example", tid);
        (await client.PostAsJsonAsync("/api/onboarding/register", new { companyName = "Gama" })).EnsureSuccessStatusCode();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SignetMail.Api.Data.SignetMailDbContext>();
            var tenant = db.Tenants.Single(t => t.EntraTenantId == tid);
            tenant.Status = SignetMail.Api.Data.TenantStatus.Suspended;
            await db.SaveChangesAsync();
        }

        await factory.Services.GetRequiredService<TenantStore>().ReloadAsync();
        using var response = await client.GetAsync("/api/portal/me");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("tenant_suspended", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Consent_callback_accepts_only_valid_signed_state()
    {
        using var factory = MultiTenantFactory();
        await factory.CreateReadyClientAsync();
        var tid = Guid.NewGuid().ToString();
        var owner = Client(factory, "boss@delta.example", tid);
        (await owner.PostAsJsonAsync("/api/onboarding/register", new { companyName = "Delta" })).EnsureSuccessStatusCode();

        var url = JsonNode.Parse(await owner.GetStringAsync("/api/onboarding/consent-url"))!["url"]!.GetValue<string>();
        Assert.Contains($"/{tid}/adminconsent", url);
        var state = Uri.UnescapeDataString(System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!);

        var anonymous = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var forged = await anonymous.GetAsync($"/api/onboarding/consent-callback?tenant={tid}&admin_consent=True&state=forged");
        Assert.EndsWith("consent=invalid", forged.Headers.Location!.ToString());

        using var denied = await anonymous.GetAsync($"/api/onboarding/consent-callback?tenant={tid}&error=access_denied&state={Uri.EscapeDataString(state)}");
        Assert.EndsWith("consent=denied", denied.Headers.Location!.ToString());

        using var wrongTenant = await anonymous.GetAsync($"/api/onboarding/consent-callback?tenant={Guid.NewGuid()}&admin_consent=True&state={Uri.EscapeDataString(state)}");
        Assert.EndsWith("consent=invalid", wrongTenant.Headers.Location!.ToString());

        using var ok = await anonymous.GetAsync($"/api/onboarding/consent-callback?tenant={tid}&admin_consent=True&state={Uri.EscapeDataString(state)}");
        Assert.EndsWith("consent=ok", ok.Headers.Location!.ToString());
        var status = JsonNode.Parse(await owner.GetStringAsync("/api/onboarding/status"))!;
        Assert.True(status["consented"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Onboarding_is_off_in_single_tenant_mode()
    {
        using var factory = new ApiFactory();
        var client = await factory.CreateUserClientAsync("ana.novak@primer.si");
        using var response = await client.GetAsync("/api/onboarding/status");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
