using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Activity;

namespace SignetMail.Api.Tests;

/// <summary>Pregled in Uporabniki: kdo dobi podpis in kdaj ga je nazadnje dobil po kanalu (add-in, agent).</summary>
public sealed class OverviewTests
{
    private const string Owner = "ana.novak@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Overview(int DirectoryUsers, int UsersWithSignature, int ActiveAddin, int ActiveAgent, int ActiveAny);
    private sealed record SyncResult(DateTimeOffset? LastSyncUtc, int DirectoryUsers, string? Error);
    private sealed record UserRow(string Upn, string? Signature, DateTime? LastAddinUtc, string? AddinVersion, DateTime? LastAgentUtc, string? AgentVersion);

    [Fact]
    public async Task Delivered_signatures_show_up_per_channel()
    {
        using var factory = new ApiFactory();
        var ana = await factory.CreateUserClientAsync(Owner);
        using (var addin = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=new"))
        {
            addin.Headers.Add(ClientActivityRecorder.ClientHeader, "addin/1.2.0");
            Assert.Equal(HttpStatusCode.OK, (await ana.SendAsync(addin)).StatusCode);
        }

        var marko = await factory.CreateUserClientAsync("marko.kranjc@primer.si");
        using (var agent = new HttpRequestMessage(HttpMethod.Get, "/api/v1/signature?kind=new"))
        {
            agent.Headers.UserAgent.ParseAdd("SignetMail.Agent/0.2.0");
            Assert.Equal(HttpStatusCode.OK, (await marko.SendAsync(agent)).StatusCode);
        }

        await factory.Services.GetRequiredService<ClientActivityRecorder>().FlushAsync();

        var overview = JsonSerializer.Deserialize<Overview>(await (await ana.GetAsync("/api/portal/overview")).Content.ReadAsStringAsync(), Json)!;
        Assert.True(overview.DirectoryUsers >= 3);
        Assert.True(overview.UsersWithSignature >= 2);
        Assert.Equal(1, overview.ActiveAddin);
        Assert.Equal(1, overview.ActiveAgent);
        Assert.Equal(2, overview.ActiveAny);

        var users = JsonSerializer.Deserialize<List<UserRow>>(await (await ana.GetAsync("/api/portal/users")).Content.ReadAsStringAsync(), Json)!;
        var anaRow = users.Single(u => u.Upn == Owner);
        Assert.NotNull(anaRow.LastAddinUtc);
        Assert.Equal("1.2.0", anaRow.AddinVersion);
        Assert.Null(anaRow.LastAgentUtc);
        var markoRow = users.Single(u => u.Upn == "marko.kranjc@primer.si");
        Assert.Equal("0.2.0", markoRow.AgentVersion);

        var inactive = JsonSerializer.Deserialize<List<UserRow>>(await (await ana.GetAsync("/api/portal/users?filter=inactive")).Content.ReadAsStringAsync(), Json)!;
        Assert.DoesNotContain(inactive, u => u.Upn == Owner);
    }

    [Fact]
    public async Task Users_list_needs_an_admin()
    {
        using var factory = new ApiFactory();
        var nobody = await factory.CreateUserClientAsync("spela.zupan@primer.si");

        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/portal/users")).StatusCode);
    }

    [Fact]
    public async Task Manual_sync_reloads_the_directory_and_then_waits()
    {
        using var factory = new ApiFactory();
        var ana = await factory.CreateUserClientAsync(Owner);

        var first = await ana.PostAsync("/api/portal/directory/sync", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var result = JsonSerializer.Deserialize<SyncResult>(await first.Content.ReadAsStringAsync(), Json)!;
        Assert.Null(result.Error);
        Assert.NotNull(result.LastSyncUtc);
        Assert.True(result.DirectoryUsers > 0);

        // Drugi klic takoj za prvim ne sme znova obremeniti imenika.
        var second = await ana.PostAsync("/api/portal/directory/sync", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.NotNull(second.Headers.RetryAfter);
    }

    [Fact]
    public async Task Manual_sync_needs_an_admin()
    {
        using var factory = new ApiFactory();
        var nobody = await factory.CreateUserClientAsync("spela.zupan@primer.si");

        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsync("/api/portal/directory/sync", null)).StatusCode);
    }
}
