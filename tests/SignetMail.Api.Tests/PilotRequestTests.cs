using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SignetMail.Api.Data;

namespace SignetMail.Api.Tests;

public sealed class PilotRequestTests
{
    private static ApiFactory PilotFactory() => new()
    {
        Settings = new()
        {
            ["SignetMail:Pilots:Enabled"] = "true",
            ["SignetMail:Pilots:BaseDomain"] = "signetmail.si",
            ["SignetMail:Legal:OperatorName"] = "Test s.p.",
            ["SignetMail:Legal:Address"] = "Ulica 1, 2000 Maribor",
            ["SignetMail:Legal:RegistrationNumber"] = "1234567000",
            ["SignetMail:Legal:ContactEmail"] = "info@test.example",
        },
    };

    private static object Valid(string slug = "acme", bool accept = true) => new
    {
        company = "Acme d.o.o.",
        domain = "acme.si",
        contactName = "Ana Novak",
        contactEmail = "ana@acme.si",
        slug,
        acceptTerms = accept,
    };

    [Fact]
    public async Task Request_is_stored_and_answers_with_an_onboarding_link()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/public/pilot-request", Valid());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Equal("acme.signetmail.si", body!["host"]);
        Assert.Contains("/uvod/", body["onboardingUrl"], StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>();
        var stored = db.PilotRequests.Single();
        Assert.Equal(PilotRequestStatus.New, stored.Status);
        Assert.NotEqual(default, stored.TermsAcceptedUtc);
        Assert.True(stored.Token.Length >= 32);
    }

    [Fact]
    public async Task Without_accepting_the_terms_nothing_is_stored()
    {
        using var factory = PilotFactory();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/public/pilot-request", Valid(accept: false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.Empty(scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests);
    }

    [Fact]
    public async Task The_same_subdomain_cannot_be_taken_twice()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/public/pilot-request", Valid())).StatusCode);
        var second = await client.PostAsJsonAsync("/api/public/pilot-request", Valid());

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Theory]
    [InlineData("ACME d.o.o.")]
    [InlineData("acme")]
    public async Task An_invalid_domain_is_refused(string domain)
    {
        using var factory = PilotFactory();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/public/pilot-request",
            new { company = "Acme", domain, contactName = "Ana Novak", contactEmail = "ana@acme.si", slug = "acme", acceptTerms = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_onboarding_page_shows_the_customers_own_redirect_uris()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/public/pilot-request", Valid());

        string token;
        using (var scope = factory.Services.CreateScope())
        {
            token = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests.Single().Token;
        }

        var page = await client.GetStringAsync($"/uvod/{token}");

        Assert.Contains("https://acme.signetmail.si/portal/", page, StringComparison.Ordinal);
        Assert.Contains("brk-multihub://acme.signetmail.si", page, StringComparison.Ordinal);
        Assert.Contains("Acme d.o.o.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_customer_can_write_the_two_identifiers_but_only_as_guids()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/public/pilot-request", Valid());
        string token;
        using (var scope = factory.Services.CreateScope())
        {
            token = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests.Single().Token;
        }

        var bad = await client.PostAsJsonAsync($"/api/public/pilot-request/{token}/entra", new { tenantId = "ni-guid", clientId = "tudi-ne" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var tenant = Guid.NewGuid().ToString();
        var app = Guid.NewGuid().ToString();
        var good = await client.PostAsJsonAsync($"/api/public/pilot-request/{token}/entra", new { tenantId = tenant, clientId = app });
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);

        using var check = factory.Services.CreateScope();
        var stored = check.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests.Single();
        Assert.Equal(tenant, stored.EntraTenantId);
        Assert.Equal(app, stored.EntraClientId);
    }

    /// <summary>Podjetje na Google Workspace mora dobiti svoja navodila, ne registracije aplikacije v Entri.</summary>
    [Fact]
    public async Task A_google_company_gets_google_instructions()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/public/pilot-request", new
        {
            company = "Acme d.o.o.",
            domain = "acme.si",
            contactName = "Ana Novak",
            contactEmail = "ana@acme.si",
            slug = "acme",
            platform = "google",
            acceptTerms = true,
        });

        string token;
        using (var scope = factory.Services.CreateScope())
        {
            var stored = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests.Single();
            Assert.Equal("google", stored.Platform);
            token = stored.Token;
        }

        var page = await client.GetStringAsync($"/uvod/{token}");
        Assert.Contains("gmail.settings.basic", page, StringComparison.Ordinal);
        Assert.DoesNotContain("brk-multihub", page, StringComparison.Ordinal);

        var saved = await client.PostAsJsonAsync($"/api/public/pilot-request/{token}/google",
            new { adminEmail = "admin@acme.si", clientId = "123-abc.apps.googleusercontent.com" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var wrongPlatform = await client.PostAsJsonAsync($"/api/public/pilot-request/{token}/entra",
            new { tenantId = Guid.NewGuid().ToString(), clientId = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.NotFound, wrongPlatform.StatusCode);
    }

    [Fact]
    public async Task A_google_client_id_must_look_like_one()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/public/pilot-request", new
        {
            company = "Acme", domain = "acme.si", contactName = "Ana Novak", contactEmail = "ana@acme.si",
            slug = "acme", platform = "google", acceptTerms = true,
        });
        string token;
        using (var scope = factory.Services.CreateScope())
        {
            token = scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests.Single().Token;
        }

        var bad = await client.PostAsJsonAsync($"/api/public/pilot-request/{token}/google",
            new { adminEmail = "admin@acme.si", clientId = "ni-google-odjemalec" });

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    /// <summary>
    /// Baza iz starejše različice ima tabelo prijav brez novih stolpcev; tabele nastajajo s
    /// CREATE TABLE IF NOT EXISTS, zato ne nastanejo sami. Prav to je na strežniku pomenilo 500 pri vsaki oddaji.
    /// </summary>
    [Fact]
    public async Task A_database_from_an_older_version_gets_the_new_columns()
    {
        var file = Path.Combine(Path.GetTempPath(), $"signetmail-{Guid.NewGuid():N}.db");
        Dictionary<string, string?> settings = new()
        {
            ["SignetMail:Pilots:Enabled"] = "true",
            ["SignetMail:Pilots:BaseDomain"] = "signetmail.si",
            ["SignetMail:Database:ConnectionString"] = $"Data Source={file}",
        };

        try
        {
            using (var first = new ApiFactory { Settings = settings })
            {
                using var warmUp = first.CreateClient();
                await warmUp.GetAsync("/health");
            }

            // Stanje pred to izdajo: tabela brez stolpcev, ki so prišli z Google potjo.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            await using (var old = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file}"))
            {
                await old.OpenAsync();
                foreach (var column in new[] { "Platform", "GoogleAdminEmail", "GoogleClientId" })
                {
                    await using var drop = old.CreateCommand();
                    drop.CommandText = $"ALTER TABLE \"PilotRequests\" DROP COLUMN \"{column}\"";
                    await drop.ExecuteNonQueryAsync();
                }
            }

            using var factory = new ApiFactory { Settings = settings };
            var response = await factory.CreateClient().PostAsJsonAsync("/api/public/pilot-request", Valid());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public async Task An_unknown_token_is_not_found()
    {
        using var factory = PilotFactory();

        var response = await factory.CreateClient().GetAsync("/uvod/0123456789abcdef0123456789abcdef");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Podatki ponudnika so neobvezni: prijava deluje tudi brez njih, zapis o privolitvi pa še vedno nastane.</summary>
    [Fact]
    public async Task The_form_works_without_the_providers_company_details()
    {
        using var factory = new ApiFactory { Settings = new() { ["SignetMail:Pilots:Enabled"] = "true", ["SignetMail:Pilots:BaseDomain"] = "signetmail.si" } };

        var response = await factory.CreateClient().PostAsJsonAsync("/api/public/pilot-request", Valid());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.Single(scope.ServiceProvider.GetRequiredService<SignetMailDbContext>().PilotRequests);
    }

    /// <summary>
    /// Obrazec stoji na predstavitveni strani, API pa na poddomeni. Brez teh glav brskalnik POST zavrne,
    /// še preden pride do strežnika — kar se je zgodilo pri prvem pravem poskusu oddaje.
    /// </summary>
    [Fact]
    public async Task The_form_may_be_submitted_from_the_marketing_site()
    {
        using var factory = PilotFactory();
        var client = factory.CreateClient();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/public/pilot-request");
        preflight.Headers.Add("Origin", "https://signetmail.si");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var answer = await client.SendAsync(preflight);

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal("https://signetmail.si", answer.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("POST", answer.Headers.GetValues("Access-Control-Allow-Methods").Single(), StringComparison.Ordinal);
        Assert.Contains("Content-Type", answer.Headers.GetValues("Access-Control-Allow-Headers").Single(), StringComparison.OrdinalIgnoreCase);

        using var post = new HttpRequestMessage(HttpMethod.Post, "/api/public/pilot-request")
        {
            Content = JsonContent.Create(Valid()),
        };
        post.Headers.Add("Origin", "https://signetmail.si");
        using var created = await client.SendAsync(post);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal("https://signetmail.si", created.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task An_unknown_site_gets_no_cors_headers()
    {
        using var factory = PilotFactory();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/public/pilot-request");
        preflight.Headers.Add("Origin", "https://nekdo-drug.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var answer = await factory.CreateClient().SendAsync(preflight);

        Assert.False(answer.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Without_the_switch_the_form_does_not_exist()
    {
        using var factory = new ApiFactory();

        var response = await factory.CreateClient().PostAsJsonAsync("/api/public/pilot-request", Valid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
