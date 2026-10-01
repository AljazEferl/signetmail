using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Data;
using SignetMail.Api.Signatures;

namespace SignetMail.Api.Tests;

/// <summary>Časovno omejena pravila (akcije): začetek, konec, samodejni izklop in nadgradnja obstoječe baze.</summary>
public sealed class RuleScheduleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "ana.novak@primer.si";
    private const string Marko = "marko.kranjc@primer.si";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record Org(Guid Id, string Slug, Guid? ParentId);
    private sealed record Created(Guid Id);
    private sealed record Signature(string TemplateId, string Html);
    private sealed record RuleItem(Guid Id, Guid TemplateId, bool Enabled, string State, DateTime? StartsUtc, DateTime? EndsUtc);
    private sealed record AuditItem(string Actor, string Action, string Summary);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, string url, object? body = null) => client.PostAsJsonAsync(url, body ?? new { }, Json);

    [Fact]
    public async Task Campaign_applies_only_inside_its_window_and_is_switched_off_after_it_ends()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var marko = await factory.CreateUserClientAsync(Marko);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;

        var slug = $"akcija-{Guid.NewGuid():N}"[..20];
        var templateId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/templates", new { slug, name = slug }))).Id;
        Assert.True((await owner.PutAsJsonAsync($"/api/portal/templates/{templateId}",
            new { name = slug, description = (string?)null, newHtml = "<b>AKCIJA {{ user.displayName }}</b>", newText = "AKCIJA", replyHtml = (string?)null, replyText = (string?)null }, Json)).IsSuccessStatusCode);
        Assert.True((await Post(owner, $"/api/portal/templates/{templateId}/publish")).IsSuccessStatusCode);

        var now = DateTime.UtcNow;
        var ruleId = (await Read<Created>(await Post(owner, $"/api/portal/organizations/{root}/rules",
            new { templateId, priority = 1, upnSuffix = Marko, startsUtc = now.AddDays(1), endsUtc = now.AddDays(3) }))).Id;

        try
        {
            // Pred začetkom: pravilo čaka, Marko dobi navaden podpis.
            Assert.Equal("default", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).TemplateId);
            Assert.Equal("Scheduled", await StateOf(owner, ruleId));

            // Med akcijo: Marko dobi akcijski podpis.
            factory.Clock.Pinned = new DateTimeOffset(now.AddDays(2));
            Assert.Equal(slug, (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).TemplateId);
            Assert.Equal("Active", await StateOf(owner, ruleId));

            // Po koncu: podpis se vrne na privzetega, še preden se pravilo izklopi (čas se preverja ob vsaki zahtevi).
            factory.Clock.Pinned = new DateTimeOffset(now.AddDays(4));
            Assert.Equal("default", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).TemplateId);
            Assert.Equal("Expired", await StateOf(owner, ruleId));

            // Opravilo ob izteku izklopi pravilo in to zapiše v revizijsko sled; ponovni zagon ne naredi nič.
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var expiry = scope.ServiceProvider.GetRequiredService<RuleExpiry>();
                Assert.True(await expiry.ExpireAsync(factory.Clock.GetUtcNow()) >= 1);
                Assert.Equal(0, await expiry.ExpireAsync(factory.Clock.GetUtcNow()));
            }

            var rule = (await Read<List<RuleItem>>(await owner.GetAsync("/api/portal/rules"))).Single(r => r.Id == ruleId);
            Assert.False(rule.Enabled);
            Assert.Equal("Expired", rule.State);
            var audit = await Read<List<AuditItem>>(await owner.GetAsync($"/api/portal/audit?organizationId={root}&take=200"));
            Assert.Contains(audit, a => a.Action == "rule.expire" && a.Actor == "system" && a.Summary.Contains(slug));
            Assert.Equal("default", (await Read<Signature>(await marko.GetAsync("/api/v1/signature"))).TemplateId);
        }
        finally
        {
            factory.Clock.Pinned = null;
        }
    }

    [Fact]
    public async Task Invalid_windows_are_rejected_and_extending_an_expired_rule_works()
    {
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = (await Read<List<Org>>(await owner.GetAsync("/api/portal/organizations"))).Single(o => o.ParentId is null).Id;
        var templates = await Read<List<JsonElement>>(await owner.GetAsync($"/api/portal/organizations/{root}/templates"));
        var templateId = templates.First(t => t.GetProperty("slug").GetString() == "default").GetProperty("id").GetGuid();
        var now = DateTime.UtcNow;

        // Konec pred začetkom in vključeno pravilo s koncem v preteklosti nimata smisla.
        var url = $"/api/portal/organizations/{root}/rules";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, url, new { templateId, startsUtc = now.AddDays(2), endsUtc = now.AddDays(1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(owner, url, new { templateId, endsUtc = now.AddHours(-1) })).StatusCode);

        // Izklopljeno pravilo s koncem v preteklosti je dovoljeno (arhiv); vklop z novim koncem v prihodnosti tudi.
        var ruleId = (await Read<Created>(await Post(owner, url, new { templateId, priority = 5000, enabled = false, upnSuffix = "nihce@primer.si", endsUtc = now.AddHours(-1) }))).Id;
        Assert.Equal("Expired", await StateOf(owner, ruleId));
        var update = await owner.PutAsJsonAsync($"/api/portal/rules/{ruleId}",
            new { templateId, priority = 5000, enabled = true, upnSuffix = "nihce@primer.si", endsUtc = now.AddDays(1) }, Json);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        Assert.Equal("Active", await StateOf(owner, ruleId));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/portal/rules/{ruleId}")).StatusCode);
    }

    private static async Task<string> StateOf(HttpClient owner, Guid ruleId) =>
        (await Read<List<RuleItem>>(await owner.GetAsync("/api/portal/rules"))).Single(r => r.Id == ruleId).State;
}

/// <summary>Baza, ustvarjena pred uvedbo akcij (brez stolpcev StartsUtc/EndsUtc), se ob zagonu nadgradi.</summary>
public sealed class SchemaUpgradeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Missing_rule_schedule_columns_are_added_on_startup_without_losing_rules()
    {
        await factory.CreateReadyClientAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var before = await db.Rules.CountAsync();
        Assert.True(before > 0);

        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Rules\" DROP COLUMN \"StartsUtc\"");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Rules\" DROP COLUMN \"EndsUtc\"");
        Assert.DoesNotContain("StartsUtc", await Columns(db));

        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

        var columns = await Columns(db);
        Assert.Contains("StartsUtc", columns);
        Assert.Contains("EndsUtc", columns);
        Assert.Equal(before, await db.Rules.CountAsync());
        // Še enkrat: nadgradnja je idempotentna.
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
    }

    private static Task<List<string>> Columns(SignetMailDbContext db) =>
        db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Rules')").ToListAsync();
}
