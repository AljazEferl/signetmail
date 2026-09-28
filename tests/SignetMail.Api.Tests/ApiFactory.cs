using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SignetMail.Api.Tests;

/// <summary>
/// Celoten API v pomnilniku (TestServer) v okolju Development:
/// vzorčni uporabniki, razvojna prijava in CORS za https://localhost:3000.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Korenska mapa = src/SignetMail.Api (predloge, wwwroot, sample-users.json), neodvisno od tega, kako
        // WebApplicationFactory najde rešitev (.slnx).
        builder.UseContentRoot(FindApiProjectDirectory());
        // Lokalna datoteka razvijalca ne sme vplivati na teste.
        builder.UseSetting("SignetMail:Directory:LocalSampleFile", "");

        // Negotiate (Kerberos) handler zahteva IConnectionItemsFeature, ki ga ima Kestrel, TestServer pa ne.
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ConnectionItemsStartupFilter>());
    }

    private sealed class ConnectionItemsStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Features.Set<IConnectionItemsFeature>(new ConnectionItems());
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class ConnectionItems : IConnectionItemsFeature
    {
        public IDictionary<object, object?> Items { get; set; } = new Dictionary<object, object?>();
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
