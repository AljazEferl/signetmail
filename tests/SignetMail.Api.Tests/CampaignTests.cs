using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;

namespace SignetMail.Api.Tests;

/// <summary>Kampanje s pasico: vstavitev v podpis, štetje klikov in vstavitev (brez osebnih podatkov), konec kampanje.</summary>
public sealed class CampaignTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Firefox/130.0";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, Guid? ParentId);
    private sealed record Created(Guid Id);
    private sealed record Signature(string TemplateId, string Html, string Text, string Hash);
    private sealed record CampaignItem(Guid Id, string State, long Served, long Clicks, string UtmCampaign, bool CanEdit);
    private sealed record DayItem(string Day, long Served, long Clicks);
    private sealed record Stats(Guid Id, string Name, long Served, long Clicks, List<DayItem> Days);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private async Task<HttpClient> NoRedirectClient()
    {
        await factory.CreateReadyClientAsync();
        return factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    private static object Input(string name, DateTime? starts = null, DateTime? ends = null, string? target = null, string? banner = null) => new
    {
        name,
        bannerUrl = banner ?? "https://primer.si/banner.png",
        targetUrl = target ?? "https://primer.si/akcija?ref=podpis",
        altText = "Jesenska akcija",
        upnSuffix = Marko,
        startsUtc = starts,
        endsUtc = ends,
    };

    private Task FlushAsync() => factory.Services.GetRequiredService<CampaignStatsRecorder>().FlushAsync();

    [Fact]
    public async Task Banner_is_added_for_the_audience_and_clicks_and_insertions_are_counted_without_personal_data()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var marko = await factory.CreateUserClientAsync(Marko);
        var anonymous = await NoRedirectClient();
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;

        var before = await Read<Signature>(await marko.GetAsync("/api/v1/signature"));
        Assert.DoesNotContain("/c/", before.Html);

        var name = "Jesenska akcija – čevlji";
        var id = (await Read<Created>(await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/campaigns", Input(name), Json))).Id;
        try
        {
            // Pasica gre samo ciljnemu občinstvu, v besedilni različici je povezava, odtis se spremeni.
            var withBanner = await Read<Signature>(await marko.GetAsync("/api/v1/signature"));
            Assert.Contains($"/c/{id}\"", withBanner.Html);
            Assert.Contains("https://primer.si/banner.png", withBanner.Html);
            Assert.Contains($"/c/{id}", withBanner.Text);
            Assert.NotEqual(before.Hash, withBanner.Hash);
            Assert.DoesNotContain("/c/", (await Read<Signature>(await owner.GetAsync("/api/v1/signature"))).Html);
            // Odgovori pasice privzeto nimajo.
            Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature?kind=reply"))).Html);

            // Drugi klic Markove vstavitve = 2 vstavitvi (en klic je bil zgoraj, en tu).
            await marko.GetAsync("/api/v1/signature");

            // Klik človeka: preusmeritev z UTM oznakami, obstoječi parametri ostanejo.
            using var human = new HttpRequestMessage(HttpMethod.Get, $"/c/{id}");
            human.Headers.UserAgent.ParseAdd(Browser);
            var redirect = await anonymous.SendAsync(human);
            Assert.Equal(HttpStatusCode.Found, redirect.StatusCode);
            var location = redirect.Headers.Location!.ToString();
            Assert.StartsWith("https://primer.si/akcija?ref=podpis&utm_source=email-signature&utm_medium=email&utm_campaign=jesenska-akcija-cevlji", location);
            Assert.Equal("no-referrer", redirect.Headers.GetValues("Referrer-Policy").Single());
            Assert.False(redirect.Headers.Contains("Set-Cookie"));

            // Roboti, predogledi in HEAD se preusmerijo, a ne štejejo.
            using var bot = new HttpRequestMessage(HttpMethod.Get, $"/c/{id}");
            bot.Headers.UserAgent.ParseAdd("Mozilla/5.0 BingPreview/1.0b");
            Assert.Equal(HttpStatusCode.Found, (await anonymous.SendAsync(bot)).StatusCode);
            using var head = new HttpRequestMessage(HttpMethod.Head, $"/c/{id}");
            head.Headers.UserAgent.ParseAdd(Browser);
            Assert.Equal(HttpStatusCode.Found, (await anonymous.SendAsync(head)).StatusCode);
            using var noAgent = new HttpRequestMessage(HttpMethod.Get, $"/c/{id}");
            Assert.Equal(HttpStatusCode.Found, (await anonymous.SendAsync(noAgent)).StatusCode);

            await FlushAsync();
            var stats = await Read<Stats>(await owner.GetAsync($"/api/portal/campaigns/{id}/stats"));
            Assert.Equal(2, stats.Served);
            Assert.Equal(1, stats.Clicks);
            Assert.Equal(name, stats.Name);
            Assert.Equal(DateTime.UtcNow.ToString("yyyy-MM-dd"), stats.Days.Single().Day);

            var listed = (await Read<List<CampaignItem>>(await owner.GetAsync("/api/portal/campaigns"))).Single(c => c.Id == id);
            Assert.Equal("Active", listed.State);
            Assert.Equal((2, 1), (listed.Served, listed.Clicks));
            Assert.Equal("jesenska-akcija-cevlji", listed.UtmCampaign);

            // Preverimo tudi, da shramba res ne vsebuje ničesar, kar bi identificiralo prejemnika.
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
            var columns = await db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('CampaignStats')").ToListAsync();
            Assert.True(columns.Order().SequenceEqual(new[] { "CampaignId", "Clicks", "Day", "Served", "TenantId" }));

            var csv = await owner.GetAsync($"/api/portal/campaigns/{id}/stats.csv");
            Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
            var lines = (await csv.Content.ReadAsStringAsync()).Trim().Split('\n');
            Assert.Equal("day,served,clicks,ctr", lines[0]);
            Assert.EndsWith(",2,1,0.5000", lines[1]);
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/campaigns/{id}");
        }

        // Po izbrisu pasice ni več, povezava pa ni več veljavna.
        Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/c/{id}")).StatusCode);
    }

    [Fact]
    public async Task Campaign_leaves_the_signature_when_it_ends_but_old_links_keep_working_and_counting()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var marko = await factory.CreateUserClientAsync(Marko);
        var anonymous = await NoRedirectClient();
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;

        var now = DateTime.UtcNow;
        var id = (await Read<Created>(await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/campaigns",
            Input("Teden akcije", starts: now.AddDays(1), ends: now.AddDays(3)), Json))).Id;
        try
        {
            Assert.Equal("Scheduled", (await Read<List<CampaignItem>>(await owner.GetAsync("/api/portal/campaigns"))).Single(c => c.Id == id).State);
            Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

            factory.Clock.Pinned = new DateTimeOffset(now.AddDays(2));
            Assert.Contains($"/c/{id}", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);

            factory.Clock.Pinned = new DateTimeOffset(now.AddDays(4));
            Assert.DoesNotContain("/c/", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).Html);
            Assert.Equal("Ended", (await Read<List<CampaignItem>>(await owner.GetAsync("/api/portal/campaigns"))).Single(c => c.Id == id).State);

            // Mail s pasico leži v nabiralniku še mesece: klik mora delovati in se prešteti.
            using var late = new HttpRequestMessage(HttpMethod.Get, $"/c/{id}");
            late.Headers.UserAgent.ParseAdd(Browser);
            Assert.Equal(HttpStatusCode.Found, (await anonymous.SendAsync(late)).StatusCode);
            await FlushAsync();
            Assert.Equal(1, (await Read<Stats>(await owner.GetAsync($"/api/portal/campaigns/{id}/stats"))).Clicks);
        }
        finally
        {
            factory.Clock.Pinned = null;
            await owner.DeleteAsync($"/api/portal/campaigns/{id}");
        }
    }

    [Fact]
    public async Task Only_admins_manage_campaigns_and_dangerous_addresses_are_rejected()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var marko = await factory.CreateUserClientAsync(Marko);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        var url = $"/api/portal/organizations/{root}/campaigns";

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(url, Input("a", target: "http://primer.si/x"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(url, Input("a", target: "javascript:alert(1)"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(url, Input("a", banner: "data:image/png;base64,AAAA"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(url, Input("  "), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(url, Input("a", ends: DateTime.UtcNow.AddDays(-1)), Json)).StatusCode);

        // Oseba brez vloge ne more ustvarjati, brati statistike ali brisati.
        Assert.Equal(HttpStatusCode.Forbidden, (await marko.PostAsJsonAsync(url, Input("b"), Json)).StatusCode);
        var id = (await Read<Created>(await owner.PostAsJsonAsync(url, Input("zasebna"), Json))).Id;
        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await marko.GetAsync($"/api/portal/campaigns/{id}/stats")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await marko.DeleteAsync($"/api/portal/campaigns/{id}")).StatusCode);
            Assert.DoesNotContain(await Read<List<CampaignItem>>(await marko.GetAsync("/api/portal/campaigns")), c => c.Id == id);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/portal/campaigns/{Guid.NewGuid()}/stats")).StatusCode);
        }
        finally
        {
            await owner.DeleteAsync($"/api/portal/campaigns/{id}");
        }
    }

    [Fact]
    public async Task Campaign_tables_are_created_on_a_database_that_predates_them()
    {
        await factory.CreateReadyClientAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE \"CampaignStats\"");
        await db.Database.ExecuteSqlRawAsync("DROP TABLE \"Campaigns\"");

        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

        Assert.Equal(0, await db.Campaigns.CountAsync());
        Assert.Equal(0, await db.CampaignStats.CountAsync());
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
    }
}
