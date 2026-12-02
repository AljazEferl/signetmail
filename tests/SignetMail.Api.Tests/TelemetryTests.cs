using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace SignetMail.Api.Tests;

/// <summary>Izbirna anonimna statistika: privolitev lastnika, sprejem in povzetek na strežniku ponudnika.</summary>
public sealed class TelemetryTests
{
    private const string Owner = "ana.novak@primer.si";

    [Fact]
    public async Task Consent_is_unset_until_the_owner_decides_and_only_the_owner_can_change_it()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var before = JsonNode.Parse(await owner.GetStringAsync("/api/portal/telemetry"))!;
        Assert.True(before["available"]!.GetValue<bool>());
        Assert.Equal("unset", before["consent"]!.GetValue<string>());

        (await owner.PutAsJsonAsync("/api/portal/telemetry", new { granted = true })).EnsureSuccessStatusCode();
        Assert.Equal("granted", JsonNode.Parse(await owner.GetStringAsync("/api/portal/telemetry"))!["consent"]!.GetValue<string>());
        (await owner.PutAsJsonAsync("/api/portal/telemetry", new { granted = false })).EnsureSuccessStatusCode();
        Assert.Equal("declined", JsonNode.Parse(await owner.GetStringAsync("/api/portal/telemetry"))!["consent"]!.GetValue<string>());

        var marko = await factory.CreateUserClientAsync("marko.kranjc@primer.si");
        using var denied = await marko.PutAsJsonAsync("/api/portal/telemetry", new { granted = true });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Disabled_telemetry_is_not_offered_and_cannot_be_enabled()
    {
        using var factory = new ApiFactory { Settings = new() { ["SignetMail:Telemetry:Enabled"] = "false" } };
        var owner = await factory.CreateUserClientAsync(Owner);

        Assert.False(JsonNode.Parse(await owner.GetStringAsync("/api/portal/telemetry"))!["available"]!.GetValue<bool>());
        using var put = await owner.PutAsJsonAsync("/api/portal/telemetry", new { granted = true });
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
    }

    [Fact]
    public async Task Pings_are_ignored_unless_this_server_accepts_them()
    {
        using var factory = new ApiFactory();
        await factory.CreateReadyClientAsync();
        using var response = await factory.CreateClient().PostAsJsonAsync("/api/telemetry/ping",
            new { installId = Guid.NewGuid().ToString("N"), version = "1.0.0", bucket = "11-50" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Accepted_pings_are_counted_by_bucket_and_bad_ones_are_rejected()
    {
        using var factory = new ApiFactory { Settings = new() { ["SignetMail:Telemetry:AcceptPings"] = "true" } };
        var owner = await factory.CreateUserClientAsync(Owner);
        var anonymous = factory.CreateClient();
        var id = Guid.NewGuid().ToString("N");

        (await anonymous.PostAsJsonAsync("/api/telemetry/ping", new { installId = id, version = "1.0.0", bucket = "11-50" })).EnsureSuccessStatusCode();
        (await anonymous.PostAsJsonAsync("/api/telemetry/ping", new { installId = id, version = "1.0.1", bucket = "51-100" })).EnsureSuccessStatusCode(); // ista namestitev
        (await anonymous.PostAsJsonAsync("/api/telemetry/ping", new { installId = Guid.NewGuid().ToString("N"), version = "1.0.0", bucket = "251+" })).EnsureSuccessStatusCode();

        using var badBucket = await anonymous.PostAsJsonAsync("/api/telemetry/ping", new { installId = id, version = "1.0.0", bucket = "999" });
        using var badId = await anonymous.PostAsJsonAsync("/api/telemetry/ping", new { installId = "not-a-guid", version = "1.0.0", bucket = "1-10" });
        Assert.Equal(HttpStatusCode.BadRequest, badBucket.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badId.StatusCode);

        var summary = JsonNode.Parse(await owner.GetStringAsync("/api/portal/telemetry/summary"))!;
        Assert.Equal(2, summary["installations"]!.GetValue<int>());
        Assert.Equal(1, summary["byBucket"]!["51-100"]!.GetValue<int>());
        Assert.Equal(1, summary["byBucket"]!["251+"]!.GetValue<int>());
        Assert.Equal(0, summary["byBucket"]!["11-50"]!.GetValue<int>());
    }

    [Fact]
    public async Task Changes_are_locked_until_the_owner_finishes_the_setup()
    {
        using var factory = new ApiFactory { Settings = new() { ["SignetMail:Telemetry:RequireAcceptance"] = "true" } };
        var owner = await factory.CreateUserClientAsync(Owner);

        using var locked = await owner.PostAsJsonAsync("/api/portal/organizations", new { name = "Acme", slug = "acme" });
        Assert.Equal(HttpStatusCode.Forbidden, locked.StatusCode);
        Assert.Contains("anonymous statistics", await locked.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        (await owner.PutAsJsonAsync("/api/portal/telemetry", new { granted = true })).EnsureSuccessStatusCode();
        using var allowed = await owner.PostAsJsonAsync("/api/portal/organizations", new { name = "Acme", slug = "acme" });
        Assert.NotEqual(HttpStatusCode.Forbidden, allowed.StatusCode);
    }
}
