using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SignetMail.Api.Tests;

/// <summary>Polja, ki jih uporabnik izpolni sam, in obvestila v portalu.</summary>
public sealed class PersonalFieldTests
{
    private const string Owner = "ana.novak@primer.si";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record MyField(string Key, string Label, string? Value);
    private sealed record Created(Guid Id);
    private sealed record Org(Guid Id, Guid? ParentId);
    private sealed record Notification(string Kind, string Subject, string Link);

    [Fact]
    public async Task Owner_defines_fields_person_fills_them_and_the_signature_uses_them()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync("/api/portal/personal-fields", new[] { new { key = "linkedin", label = "LinkedIn" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync("/api/portal/personal-fields", new[] { new { key = "Bad Key", label = "x" } })).StatusCode);

        var marko = await factory.CreateUserClientAsync("marko.kranjc@primer.si");
        Assert.Equal(HttpStatusCode.Forbidden, (await marko.PutAsJsonAsync("/api/portal/personal-fields", new[] { new { key = "x", label = "x" } })).StatusCode);

        var mine = JsonSerializer.Deserialize<List<MyField>>(await marko.GetStringAsync("/api/v1/me/fields"), Json)!;
        Assert.Equal("linkedin", Assert.Single(mine).Key);
        Assert.Equal(HttpStatusCode.NoContent, (await marko.PutAsJsonAsync("/api/v1/me/fields", new { values = new Dictionary<string, string> { ["linkedin"] = "https://linkedin.com/in/marko" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await marko.PutAsJsonAsync("/api/v1/me/fields", new { values = new Dictionary<string, string> { ["other"] = "x" } })).StatusCode);

        // Predloga z {{ user.my.linkedin }} je objavljena za vse in vrne Markovo vrednost.
        var root = JsonSerializer.Deserialize<List<Org>>(await owner.GetStringAsync("/api/portal/organizations"), Json)!.Single(o => o.ParentId is null).Id;
        var slug = $"my-{Guid.NewGuid():N}"[..16];
        var template = JsonSerializer.Deserialize<Created>(await (await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/templates", new { slug, name = slug })).Content.ReadAsStringAsync(), Json)!.Id;
        Assert.True((await owner.PutAsJsonAsync($"/api/portal/templates/{template}", new { name = slug, description = (string?)null, newHtml = "<p>{{ user.my.linkedin }}</p>", newText = "{{ user.my.linkedin }}", replyHtml = (string?)null, replyText = (string?)null })).IsSuccessStatusCode);
        Assert.True((await owner.PostAsJsonAsync($"/api/portal/templates/{template}/publish", new { comment = "test" })).IsSuccessStatusCode);
        Assert.True((await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/rules", new { templateId = template, priority = -100, enabled = true, people = new[] { "marko.kranjc@primer.si" } })).IsSuccessStatusCode);

        var signature = await marko.GetStringAsync("/api/v1/signature?kind=new");
        Assert.Contains("https://linkedin.com/in/marko", signature);
    }

    [Fact]
    public async Task Owner_sees_templates_waiting_for_review()
    {
        using var factory = new ApiFactory();
        var owner = await factory.CreateUserClientAsync(Owner);
        var root = JsonSerializer.Deserialize<List<Org>>(await owner.GetStringAsync("/api/portal/organizations"), Json)!.Single(o => o.ParentId is null).Id;
        var slug = $"rv-{Guid.NewGuid():N}"[..16];
        var template = JsonSerializer.Deserialize<Created>(await (await owner.PostAsJsonAsync($"/api/portal/organizations/{root}/templates", new { slug, name = slug })).Content.ReadAsStringAsync(), Json)!.Id;
        Assert.True((await owner.PostAsJsonAsync($"/api/portal/templates/{template}/submit", new { comment = "prosim pregled" })).IsSuccessStatusCode);

        var notifications = JsonSerializer.Deserialize<List<Notification>>(await owner.GetStringAsync("/api/portal/notifications"), Json)!;
        Assert.Contains(notifications, n => n.Kind == "review" && n.Subject == slug && n.Link == $"/templates/{template}");
    }
}
