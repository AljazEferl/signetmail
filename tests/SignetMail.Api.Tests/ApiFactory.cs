using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SignetMail.Api.Tests;

/// <summary>
/// Celoten API v pomnilniku (TestServer) v okolju Development:
/// vzorčni uporabniki, razvojna prijava in CORS za https://localhost:3000.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } = Path.Combine(Path.GetTempPath(), $"signetmail-test-{Guid.NewGuid():N}.db");

    /// <summary>Ura strežnika: privzeto prava, test jo lahko premakne (npr. na konec akcije).</summary>
    public TestClock Clock { get; } = new();

    /// <summary>Javni ključ izdajatelja licenc za teste, ki preverjajo licenčne ključe.</summary>
    public string? LicensePublicKey { get; init; }

    public bool Community { get; init; }

    /// <summary>Dodatne nastavitve (npr. SignetMail:Directory:Source = Google) za teste, ki jih potrebujejo že ob zagonu.</summary>
    public Dictionary<string, string> Settings { get; init; } = [];

    /// <summary>Lažni odgovori Google API-jev (nadomesti pravi HTTP odjemalec "google").</summary>
    public HttpMessageHandler? GoogleHandler { get; init; }

    public string UploadsPath { get; } = Path.Combine(Path.GetTempPath(), $"signetmail-uploads-{Guid.NewGuid():N}");

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(DatabasePath); } catch (IOException) { }
        try { Directory.Delete(UploadsPath, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Korenska mapa = src/SignetMail.Api (predloge, wwwroot, sample-users.json), neodvisno od tega, kako
        // WebApplicationFactory najde rešitev (.slnx).
        builder.UseContentRoot(FindApiProjectDirectory());
        // Lokalna datoteka razvijalca ne sme vplivati na teste.
        builder.UseSetting("SignetMail:Directory:LocalSampleFile", "");
        // Vsaka tovarna (testni razred) ima svojo, prazno bazo.
        builder.UseSetting("SignetMail:Database:ConnectionString", $"Data Source={DatabasePath}");
        builder.UseSetting("SignetMail:Portal:UploadsPath", UploadsPath);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        // Sprejem licenčnih pogojev zaklene spremembe; poseben test ga vklopi.
        if (!Settings.ContainsKey("SignetMail:Telemetry:RequireAcceptance"))
        {
            builder.UseSetting("SignetMail:Telemetry:RequireAcceptance", "false");
        }

        // Obstoječi testi preverjajo preizkus in zaklep; Community način ima svoje teste.
        builder.UseSetting("SignetMail:License:Community", Community ? "true" : "false");
        if (LicensePublicKey is not null)
        {
            builder.UseSetting("SignetMail:License:PublicKey", LicensePublicKey);
        }

        // Pravi Negotiate (Kerberos) handler deluje samo na Kestrelu/IIS. V TestServerju ga nadomestimo
        // s handlerjem, ki se obnaša kot pravi brez Kerberos vstopnice: brez identitete, izziv 401 Negotiate.
        builder.ConfigureTestServices(services =>
        {
            services.Configure<AuthenticationOptions>(options =>
                options.Schemes.Single(s => s.Name == NegotiateDefaults.AuthenticationScheme).HandlerType =
                    typeof(NoTicketNegotiateHandler));
            if (GoogleHandler is not null)
            {
                services.AddHttpClient("google").ConfigurePrimaryHttpMessageHandler(() => GoogleHandler);
            }

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    /// <summary>Prava ura, razen če je pripeta (<see cref="Pinned"/>). Časovniki ostanejo sistemski.</summary>
    public sealed class TestClock : TimeProvider
    {
        public DateTimeOffset? Pinned { get; set; }

        public override DateTimeOffset GetUtcNow() => Pinned ?? System.GetUtcNow();

        public override long GetTimestamp() => System.GetTimestamp();

        public override long TimestampFrequency => System.TimestampFrequency;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, dueTime, period);
    }

    private sealed class NoTicketNegotiateHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

        protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            Response.Headers.WWWAuthenticate = "Negotiate";
            return Task.CompletedTask;
        }
    }

    /// <summary>Odjemalec, prijavljen kot <paramref name="upn"/> (razvojna glava).</summary>
    public async Task<HttpClient> CreateUserClientAsync(string upn)
    {
        var client = await CreateReadyClientAsync();
        client.DefaultRequestHeaders.Add("X-SignetMail-Dev-User", upn);
        return client;
    }

    /// <summary>Počaka, da se prva sinhronizacija imenika konča (health = 200).</summary>
    public async Task<HttpClient> CreateReadyClientAsync()
    {
        var client = CreateClient();
        var last = "";
        for (var i = 0; i < 50; i++)
        {
            using var response = await client.GetAsync("/health");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return client;
            }

            last = $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}";
            await Task.Delay(100);
        }

        throw new TimeoutException($"Imenik se ni sinhroniziral v 5 s. Zadnji /health: {last}");
    }

    private static string FindApiProjectDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SignetMail.Api");
            if (File.Exists(Path.Combine(candidate, "SignetMail.Api.csproj")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("Ne najdem src/SignetMail.Api nad " + AppContext.BaseDirectory);
    }
}

internal sealed record SignatureResponse(string TemplateId, string Kind, string Html, string Text, string Hash);

internal static class HttpExtensions
{
    public static Task<SignatureResponse?> ReadSignatureAsync(this HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<SignatureResponse>();
}
