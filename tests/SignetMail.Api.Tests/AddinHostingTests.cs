using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SignetMail.Api.Tests;

/// <summary>Add-in, gostovan na API-ju: config.json in manifest iz nastavitev strežnika.</summary>
public sealed class AddinHostingTests : IDisposable
{
    private readonly string _webRoot = Directory.CreateTempSubdirectory("signetmail-webroot-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_webRoot, recursive: true); } catch (IOException) { }
    }

    private WebApplicationFactory<Program> Factory(params (string Key, string Value)[] settings) =>
        new ApiFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting(WebHostDefaults.WebRootKey, _webRoot);
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

    [Fact]
    public async Task Config_without_entra_uses_dev_auth_and_request_host()
    {
        using var factory = Factory();
        var client = factory.CreateClient();

        var config = await client.GetFromJsonAsync<JsonElement>("/addin/config.json");

        Assert.Equal("http://localhost/", config.GetProperty("apiBaseUrl").GetString());
        Assert.True(config.GetProperty("devAuth").GetBoolean());
        Assert.Equal(JsonValueKind.Null, config.GetProperty("auth").ValueKind);
    }

    [Fact]
    public async Task Config_with_entra_describes_nested_app_auth()
    {
        using var factory = Factory(
            ("SignetMail:PublicUrl", "https://app.signetmail.si/"),
            ("SignetMail:Portal:ClientId", "00000000-0000-0000-0000-000000000002"),
            ("SignetMail:Portal:TenantId", "00000000-0000-0000-0000-000000000001"));
        var client = factory.CreateClient();

        var config = await client.GetFromJsonAsync<JsonElement>("/addin/config.json");

        Assert.Equal("https://app.signetmail.si/", config.GetProperty("apiBaseUrl").GetString());
        var auth = config.GetProperty("auth");
        Assert.Equal("00000000-0000-0000-0000-000000000002", auth.GetProperty("clientId").GetString());
        Assert.Equal("https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001", auth.GetProperty("authority").GetString());
        Assert.Equal("api://00000000-0000-0000-0000-000000000002/access_as_user", auth.GetProperty("scope").GetString());
    }

    [Fact]
    public async Task Classic_script_gets_the_public_url_and_diag_is_accepted()
    {
        var addin = Directory.CreateDirectory(Path.Combine(_webRoot, "addin")).FullName;
        await File.WriteAllTextAsync(Path.Combine(addin, "commands-classic.template.js"), """var api="__SIGNETMAIL_PUBLIC_URL__/";""");
        using var factory = Factory(("SignetMail:PublicUrl", "https://app.signetmail.si/"));
        var client = factory.CreateClient();

        var script = await client.GetStringAsync("/addin/commands-classic.js");
        Assert.Equal("""var api="https://app.signetmail.si/";""", script);

        var diag = await client.GetAsync("/addin/diag?e=js%3Astart&p=Android&v=4.2&h=Outlook");
        Assert.Equal(HttpStatusCode.NoContent, diag.StatusCode);
    }

    [Fact]
    public async Task Manifest_is_404_until_the_addin_is_built()
    {
        using var factory = Factory();
        var response = await factory.CreateClient().GetAsync("/addin/manifest.xml");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Manifest_points_to_the_public_url()
    {
        var addin = Directory.CreateDirectory(Path.Combine(_webRoot, "addin")).FullName;
        await File.WriteAllTextAsync(Path.Combine(addin, "manifest.template.xml"),
            """<OfficeApp><IconUrl DefaultValue="{{ADDIN_URL}}/assets/icon-64.png"/><Url DefaultValue="{{ADDIN_URL}}/commands.html"/></OfficeApp>""");
        await File.WriteAllTextAsync(Path.Combine(addin, "taskpane.html"), "<!doctype html><p>podokno</p>");
        using var factory = Factory(("SignetMail:PublicUrl", "https://app.signetmail.si"));
        var client = factory.CreateClient();

        var response = await client.GetAsync("/addin/manifest.xml");
        response.EnsureSuccessStatusCode();
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal("https://app.signetmail.si/addin/assets/icon-64.png", xml.Root!.Element("IconUrl")!.Attribute("DefaultValue")!.Value);
        Assert.DoesNotContain("{{ADDIN_URL}}", xml.ToString());
        // Statične datoteke add-ina streže isti strežnik.
        Assert.Contains("podokno", await client.GetStringAsync("/addin/taskpane.html"));
    }
}
