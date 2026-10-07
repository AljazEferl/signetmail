using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace SignetMail.Api.Tests;

/// <summary>Konzola ponudnika: samo skrbniki storitve iz imenika ponudnika; ustavitev in preizkus po stranki.</summary>
public sealed class PlatformTests
{
    private const string VendorTenant = "11111111-1111-1111-1111-111111111111";
    private const string Vendor = "vendor@signetmail.example";

    private static ApiFactory Factory() => new()
    {
        Settings = new()
        {
            ["SignetMail:MultiTenant"] = "true",
            ["SignetMail:Graph:TenantId"] = VendorTenant,
            ["SignetMail:Platform:Admins:0"] = Vendor,
            ["SignetMail:Legal:OperatorName"] = "Test s.p.",
            ["SignetMail:Legal:Address"] = "Ulica 1, 2000 Maribor",
            ["SignetMail:Legal:RegistrationNumber"] = "1234567000",
            ["SignetMail:Legal:ContactEmail"] = "info@test.example",
        },
    };

    private static HttpClient Client(ApiFactory factory, string upn, string tid)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-SignetMail-Dev-User", upn);
        client.DefaultRequestHeaders.Add("X-SignetMail-Dev-Tenant", tid);
        return client;
    }

    [Fact]
    public async Task Only_platform_admins_of_the_vendor_tenant_can_use_the_console()
    {
        using var factory = Factory();
        await factory.CreateReadyClientAsync();
        var customerTid = Guid.NewGuid().ToString();
        var customer = Client(factory, Vendor, customerTid); // isti UPN, a imenik stranke
        (await customer.PostAsJsonAsync("/api/onboarding/register", new { acceptTerms = true, companyName = "Stranka" })).EnsureSuccessStatusCode();
        using var fromCustomer = await customer.GetAsync("/api/platform/tenants");
        Assert.Equal(HttpStatusCode.Forbidden, fromCustomer.StatusCode);

        var vendor = Client(factory, Vendor, VendorTenant);
        var tenants = JsonNode.Parse(await vendor.GetStringAsync("/api/platform/tenants"))!.AsArray();
        Assert.Contains(tenants, t => t!["name"]!.GetValue<string>() == "Stranka");
        Assert.Contains(tenants, t => t!["isDefault"]!.GetValue<bool>());

        var other = Client(factory, "someone@signetmail.example", VendorTenant);
        using var denied = await other.GetAsync("/api/platform/tenants");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Suspending_a_tenant_locks_it_out_and_resuming_restores_access()
    {
        using var factory = Factory();
        await factory.CreateReadyClientAsync();
        var tid = Guid.NewGuid().ToString();
        var customer = Client(factory, "boss@kupec.example", tid);
        (await customer.PostAsJsonAsync("/api/onboarding/register", new { acceptTerms = true, companyName = "Kupec" })).EnsureSuccessStatusCode();
        var vendor = Client(factory, Vendor, VendorTenant);
        var id = JsonNode.Parse(await vendor.GetStringAsync("/api/platform/tenants"))!.AsArray()
            .Single(t => t!["name"]!.GetValue<string>() == "Kupec")!["id"]!.GetValue<string>();

        (await vendor.PostAsJsonAsync($"/api/platform/tenants/{id}/status", new { status = "Suspended" })).EnsureSuccessStatusCode();
        using var locked = await customer.GetAsync("/api/portal/me");
        Assert.Equal(HttpStatusCode.Forbidden, locked.StatusCode);

        (await vendor.PostAsJsonAsync($"/api/platform/tenants/{id}/status", new { status = "Active" })).EnsureSuccessStatusCode();
        using var back = await customer.GetAsync("/api/portal/me");
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);

        // Ponudnikovega najemnika ni mogoče ustaviti.
        var own = JsonNode.Parse(await vendor.GetStringAsync("/api/platform/tenants"))!.AsArray()
            .Single(t => t!["isDefault"]!.GetValue<bool>())!["id"]!.GetValue<string>();
        using var refuse = await vendor.PostAsJsonAsync($"/api/platform/tenants/{own}/status", new { status = "Suspended" });
        Assert.Equal(HttpStatusCode.BadRequest, refuse.StatusCode);
    }

    [Fact]
    public async Task Trial_can_be_extended_per_tenant()
    {
        using var factory = Factory();
        await factory.CreateReadyClientAsync();
        var customer = Client(factory, "boss@trial.example", Guid.NewGuid().ToString());
        (await customer.PostAsJsonAsync("/api/onboarding/register", new { acceptTerms = true, companyName = "Trial d.o.o." })).EnsureSuccessStatusCode();
        var vendor = Client(factory, Vendor, VendorTenant);
        JsonNode Row() => JsonNode.Parse(vendor.GetStringAsync("/api/platform/tenants").Result)!.AsArray()
            .Single(t => t!["name"]!.GetValue<string>() == "Trial d.o.o.")!;

        var before = Row()["license"]!["daysLeft"]!.GetValue<int>();
        Assert.InRange(before, 28, 30);
        (await vendor.PostAsJsonAsync($"/api/platform/tenants/{Row()["id"]!.GetValue<string>()}/trial", new { days = 90 })).EnsureSuccessStatusCode();
        Assert.InRange(Row()["license"]!["daysLeft"]!.GetValue<int>(), 88, 90);
    }
}
