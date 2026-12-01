using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Data;
using SignetMail.Api.Licensing;
using SignetMail.Core.Licensing;

namespace SignetMail.Api.Tests;

/// <summary>Licenca: vgrajeni trial, zaklep sprememb ob izteku (podpisi delujejo naprej), ključi in štetje uporabnikov.</summary>
public sealed class LicenseApiTests
{
    private const string Owner = "ana.novak@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record License(string State, string Kind, bool BuiltInTrial, string Customer, int? DaysLeft, int MaxUsers, int ActiveUsers, bool OverLimit, bool WritesAllowed);

    private static async Task<License> GetLicense(HttpClient client)
    {
        using var response = await client.GetAsync("/api/portal/license");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonSerializer.Deserialize<License>(body, Json)!;
    }

    private static Task<HttpResponseMessage> TryCreateOrganization(HttpClient client, string slug) =>
        client.PostAsJsonAsync("/api/portal/organizations", new { name = slug, slug, parentId = (Guid?)null }, Json);

    [Fact]
    public async Task Fresh_installation_runs_a_30_day_trial_with_50_users()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);

        var license = await GetLicense(owner);

        Assert.Equal("Active", license.State);
        Assert.True(license.BuiltInTrial);
        Assert.Equal(50, license.MaxUsers);
        Assert.InRange(license.DaysLeft ?? 0, 29, 30);
        Assert.True(license.WritesAllowed);
    }

    [Fact]
    public async Task Community_installation_has_no_expiry_and_never_locks()
    {
        using var factory = new ApiFactory { Community = true };
        var owner = await factory.CreateUserClientAsync(Owner);

        var license = await GetLicense(owner);

        Assert.Equal("Community", license.Kind);
        Assert.Equal("Active", license.State);
        Assert.Null(license.DaysLeft);
        Assert.Equal(0, license.MaxUsers);
        Assert.True(license.WritesAllowed);
    }

    [Fact]
    public async Task Community_keeps_every_feature_however_many_users()
    {
        using var factory = new ApiFactory { Community = true };
        var owner = await factory.CreateUserClientAsync(Owner);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenants = scope.ServiceProvider.GetRequiredService<SignetMail.Api.Tenancy.TenantContext>();
            using var tenant = tenants.Use(tenants.DefaultId);
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            for (var i = 0; i < 60; i++) db.LicenseUsage.Add(new LicenseUsageRow { UserHash = $"H{i:D3}", LastSeenDay = today, TenantId = tenants.DefaultId });
            await db.SaveChangesAsync();
        }

        factory.Services.GetRequiredService<LicenseService>().Invalidate();

        // Odprta koda: nobene meje in nobenega zaklepa, tudi pri 60 aktivnih uporabnikih.
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/portal/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/portal/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/portal/campaigns")).StatusCode);
        using var org = await TryCreateOrganization(owner, "still-allowed");
        Assert.True(org.IsSuccessStatusCode);

        using var signature = await owner.GetAsync("/api/v1/signature?kind=new");
        Assert.Equal(HttpStatusCode.OK, signature.StatusCode);
    }

    [Fact]
    public async Task Expired_trial_locks_changes_but_signatures_keep_being_served()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        await GetLicense(owner); // zapiše začetek preizkusa

        factory.Clock.Pinned = DateTimeOffset.UtcNow.AddDays(31);
        factory.Services.GetRequiredService<LicenseService>().Invalidate();

        var license = await GetLicense(owner);
        Assert.Equal("Expired", license.State);
        Assert.False(license.WritesAllowed);

        using var blocked = await TryCreateOrganization(owner, "locked-org");
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        Assert.Contains("license", await blocked.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // Reading and the actual job of the product continue.
        using var list = await owner.GetAsync("/api/portal/organizations");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var signature = await owner.GetAsync("/api/v1/signature?kind=new");
        Assert.Equal(HttpStatusCode.OK, signature.StatusCode);
    }

    [Fact]
    public async Task Owner_can_apply_a_valid_key_and_it_unlocks_the_system()
    {
        var issuer = LicenseCodec.GenerateKey();
        using var factory = new ApiFactory { LicensePublicKey = LicenseCodec.ExportPublicKey(issuer) };
        var owner = await factory.CreateUserClientAsync(Owner);
        await GetLicense(owner);

        var key = LicenseCodec.Sign(new LicenseClaims { Customer = "Acme d.o.o.", Kind = LicenseKind.Paid, MaxUsers = 200, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(365) }, issuer);
        using var applied = await owner.PutAsJsonAsync("/api/portal/license", new { key }, Json);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);

        var license = await GetLicense(owner);
        Assert.Equal("Paid", license.Kind);
        Assert.False(license.BuiltInTrial);
        Assert.Equal("Acme d.o.o.", license.Customer);
        Assert.Equal(200, license.MaxUsers);

        // Uporaba ključa je v revizijski sledi.
        using var audit = await owner.GetAsync("/api/portal/audit?take=20");
        Assert.Contains("license.apply", await audit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invalid_or_foreign_keys_are_rejected_and_do_not_change_the_license()
    {
        var issuer = LicenseCodec.GenerateKey();
        using var stranger = LicenseCodec.GenerateKey();
        using var factory = new ApiFactory { LicensePublicKey = LicenseCodec.ExportPublicKey(issuer) };
        var owner = await factory.CreateUserClientAsync(Owner);

        var forged = LicenseCodec.Sign(new LicenseClaims { Customer = "Forger", Kind = LicenseKind.Internal }, stranger);
        foreach (var key in new[] { forged, "garbage", "" })
        {
            using var response = await owner.PutAsJsonAsync("/api/portal/license", new { key }, Json);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.True((await GetLicense(owner)).BuiltInTrial);
    }

    [Fact]
    public async Task Only_an_owner_can_change_the_license()
    {
        using var factory = new ApiFactory();
        var marko = await factory.CreateUserClientAsync("marko.kranjc@primer.si");

        using var response = await marko.PutAsJsonAsync("/api/portal/license", new { key = "SM1.a.b" }, Json);

        Assert.True(response.StatusCode is HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Expired_paid_license_locks_changes_until_a_new_key_is_applied()
    {
        var issuer = LicenseCodec.GenerateKey();
        using var factory = new ApiFactory { LicensePublicKey = LicenseCodec.ExportPublicKey(issuer) };
        var owner = await factory.CreateUserClientAsync(Owner);

        var expired = LicenseCodec.Sign(new LicenseClaims { Customer = "Late", Kind = LicenseKind.Paid, MaxUsers = 10, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(-30) }, issuer);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync("/api/portal/license", new { key = expired }, Json)).StatusCode);
        Assert.Equal("Expired", (await GetLicense(owner)).State);
        Assert.Equal(HttpStatusCode.PaymentRequired, (await TryCreateOrganization(owner, "blocked-org")).StatusCode);

        var renewed = LicenseCodec.Sign(new LicenseClaims { Customer = "Late", Kind = LicenseKind.Paid, MaxUsers = 10, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30) }, issuer);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync("/api/portal/license", new { key = renewed }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await TryCreateOrganization(owner, "allowed-org")).StatusCode);
    }

    [Fact]
    public async Task Active_users_are_counted_from_delivered_signatures_and_stored_only_as_hashes()
    {
        using var factory = new ApiFactory();
        foreach (var upn in new[] { "ana.novak@primer.si", "marko.kranjc@primer.si", "spela.zupan@primer.si", "ana.novak@primer.si" })
        {
            var client = await factory.CreateUserClientAsync(upn);
            using var response = await client.GetAsync("/api/v1/signature?kind=new");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await factory.Services.GetRequiredService<LicenseUsageRecorder>().FlushAsync();
        factory.Services.GetRequiredService<LicenseService>().Invalidate();

        var license = await GetLicense(await factory.CreateUserClientAsync(Owner));
        Assert.Equal(3, license.ActiveUsers);

        using var scope = factory.Services.CreateScope();
        var rows = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().LicenseUsage.ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.Equal(64, r.UserHash.Length);
            Assert.DoesNotContain("@", r.UserHash);
            Assert.DoesNotContain("primer", r.UserHash, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Previews_do_not_count_as_usage()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);

        using var preview = await owner.GetAsync("/dev/preview?upn=marko.kranjc@primer.si");
        await factory.Services.GetRequiredService<LicenseUsageRecorder>().FlushAsync();
        factory.Services.GetRequiredService<LicenseService>().Invalidate();

        Assert.Equal(0, (await GetLicense(owner)).ActiveUsers);
    }
}
