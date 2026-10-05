using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using SignetMail.Api.Licensing;
using SignetMail.Api.Signatures;
using SignetMail.Api.Users;
using SignetMail.Core.Models;

namespace SignetMail.Api.Google;

public sealed record GmailPushStatus(
    bool Enabled,
    DateTimeOffset? LastRunUtc,
    int Pushed,
    int Unchanged,
    int Skipped,
    int Failed,
    IReadOnlyList<string> Errors);

/// <summary>
/// Potisne podpis vsakega uporabnika v Gmail (<c>settings.sendAs</c> primarnega naslova) z domain-wide delegation
/// (scope gmail.settings.basic). Gmail nima odjemalskega dodatka kot Outlook, zato podpis nastavimo strežniško.
/// Poslani podpis je tipa "New" (Gmail ne loči podpisa za odgovore). Nespremenjeni podpisi se ne pošiljajo ponovno.
/// </summary>
public sealed partial class GmailSignaturePublisher(
    GoogleApi google,
    UserDirectory directory,
    SignatureService signatures,
    LicenseUsageRecorder usage,
    IOptions<SignetMailOptions> options,
    TimeProvider time,
    ILogger<GmailSignaturePublisher> logger)
{
    /// <summary>Gmail sprejme podpis do 10.000 znakov.</summary>
    internal const int MaxSignatureLength = 10_000;

    private readonly ConcurrentDictionary<string, string> _pushed = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GmailPushStatus _status = new(false, null, 0, 0, 0, 0, []);

    public GmailPushStatus Status => Volatile.Read(ref _status) with { Enabled = options.Value.Google.PushSignatures };

    /// <summary>Preveri vse uporabnike in pošlje spremenjene podpise (<paramref name="force"/> pošlje vse in povozi ročne popravke uporabnikov). Hkratni klici se zaporedijo.</summary>
    public async Task<GmailPushStatus> PushAllAsync(CancellationToken cancellationToken, bool force = false)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            int pushed = 0, unchanged = 0, skipped = 0, failed = 0;
            var errors = new ConcurrentBag<string>();
            var baseUrl = options.Value.PublicUrl;

            await Parallel.ForEachAsync(directory.All, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken }, async (user, ct) =>
            {
                try
                {
                    RenderedSignature rendered;
                    try
                    {
                        rendered = await signatures.RenderAsync(user, SignatureKind.New, publicBaseUrl: baseUrl, cancellationToken: ct);
                    }
                    catch (KeyNotFoundException)
                    {
                        // Uporabnik nima dodeljenega podpisa — obstoječega ne brišemo.
                        Interlocked.Increment(ref skipped);
                        return;
                    }

                    if (rendered.Html.Length > MaxSignatureLength)
                    {
                        Interlocked.Increment(ref failed);
                        errors.Add($"{user.UserPrincipalName}: podpis je daljši od {MaxSignatureLength} znakov (omejitev Gmaila).");
                        return;
                    }

                    usage.Record(user);
                    if (!force && _pushed.TryGetValue(user.UserPrincipalName, out var last) && last == rendered.Hash)
                    {
                        Interlocked.Increment(ref unchanged);
                        return;
                    }

                    await SetSignatureAsync(user.UserPrincipalName, rendered.Html, ct);
                    _pushed[user.UserPrincipalName] = rendered.Hash;
                    Interlocked.Increment(ref pushed);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Interlocked.Increment(ref failed);
                    errors.Add($"{user.UserPrincipalName}: {ex.Message}");
                    LogUserFailed(user.UserPrincipalName, ex);
                }
            });

            var status = new GmailPushStatus(true, time.GetUtcNow(), pushed, unchanged, skipped, failed, [.. errors.Order().Take(20)]);
            Volatile.Write(ref _status, status);
            LogRun(pushed, unchanged, skipped, failed);
            return Status;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SetSignatureAsync(string email, string html, CancellationToken ct)
    {
        var address = Uri.EscapeDataString(email);
        var url = $"https://gmail.googleapis.com/gmail/v1/users/{address}/settings/sendAs/{address}";
        try
        {
            await google.SendAsync(HttpMethod.Patch, url, new JsonObject { ["signature"] = html }, GoogleApi.ScopeGmailSettings, email, ct);
        }
        catch (GoogleApiException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException("Gmail nabiralnik ne obstaja (uporabnik nima licence za Gmail?).", ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gmail podpisi: poslano {Pushed}, nespremenjeno {Unchanged}, preskočeno {Skipped}, napak {Failed}")]
    private partial void LogRun(int pushed, int unchanged, int skipped, int failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Podpisa za {User} ni mogoče nastaviti v Gmailu")]
    private partial void LogUserFailed(string user, Exception exception);
}

/// <summary>Periodično kliče <see cref="GmailSignaturePublisher"/>, ko je potiskanje vklopljeno in je imenik naložen.</summary>
public sealed partial class GmailPushService(
    GmailSignaturePublisher publisher,
    UserDirectory directory,
    SignetMail.Api.Tenancy.TenantContext tenants,
    IOptions<SignetMailOptions> options,
    TimeProvider time,
    ILogger<GmailPushService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var google = options.Value.Google;
        if (!google.PushSignatures)
        {
            return;
        }

        // Google je nastavljen v konfiguraciji strežnika, zato velja za privzetega najemnika.
        using var tenantScope = tenants.Use(tenants.DefaultId);

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(5, google.PushIntervalMinutes)), time);
        try
        {
            do
            {
                // Počakamo na prvo sinhronizacijo imenika.
                while (directory.LastSyncUtc is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), time, stoppingToken);
                }

                try
                {
                    await publisher.PushAllAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogRunFailed(ex);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Zaustavitev aplikacije.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Potiskanje podpisov v Gmail ni uspelo")]
    private partial void LogRunFailed(Exception exception);
}

public static class GoogleServiceCollectionExtensions
{
    public static IServiceCollection AddGoogleWorkspace(this IServiceCollection services)
    {
        services.AddHttpClient(GoogleApi.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<GoogleApi>();
        services.AddSingleton<GmailSignaturePublisher>();
        services.AddHostedService<GmailPushService>();
        return services;
    }
}
