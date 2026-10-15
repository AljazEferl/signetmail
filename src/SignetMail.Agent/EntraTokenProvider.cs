using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;

namespace SignetMail.Agent;

/// <summary>Kako se agent prijavi v API.</summary>
internal enum AgentAuthMode
{
    /// <summary>Najprej Entra ID (račun, s katerim je uporabnik prijavljen v Windows), sicer Kerberos.</summary>
    Auto,

    /// <summary>Samo Entra ID: za naprave, pridružene Entra ID (brez domene), in za gostovani strežnik.</summary>
    Entra,

    /// <summary>Samo Kerberos/Negotiate: računalniki v domeni in strežnik v isti domeni.</summary>
    Kerberos,
}

internal interface IAccessTokenProvider
{
    /// <summary>Vrne žeton za API ali null, če prijava z Entra ID ni na voljo (takrat se uporabi Kerberos).</summary>
    Task<string?> GetTokenAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Žeton Entra ID prek Windows Account Managerja (WAM): agent uporabi račun, s katerim je uporabnik prijavljen
/// v Windows, brez gesla in brez okna. Deluje na napravah, pridruženih Entra ID ali hibridno.
/// Podatke za prijavo (client id, authority, scope) prebere iz strežnika (/addin/config.json), zato jih ni treba vpisovati.
/// </summary>
internal sealed class EntraTokenProvider(Uri apiBase, bool allowInteractive, IAgentLog log) : IAccessTokenProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record AuthConfig(string ClientId, string Authority, string Scope);

    private sealed record ServerConfig(AuthConfig? Auth);

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        AuthConfig? auth;
        try
        {
            using var http = new HttpClient { BaseAddress = apiBase, Timeout = TimeSpan.FromSeconds(15) };
            auth = (await http.GetFromJsonAsync<ServerConfig>("addin/config.json", JsonOptions, cancellationToken))?.Auth;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            log.Info($"Nastavitev prijave Entra ID ni dosegljiva ({ex.Message}).");
            return null;
        }

        if (auth is null || string.IsNullOrWhiteSpace(auth.ClientId))
        {
            log.Info("Strežnik nima nastavljene prijave Entra ID.");
            return null;
        }

        var app = PublicClientApplicationBuilder.Create(auth.ClientId)
            .WithAuthority(auth.Authority)
            .WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = "SignetMail" })
            .WithParentActivityOrWindow(ParentWindow)
            .Build();
        string[] scopes = [auth.Scope];

        try
        {
            var result = await app.AcquireTokenSilent(scopes, PublicClientApplication.OperatingSystemAccount).ExecuteAsync(cancellationToken);
            return result.AccessToken;
        }
        catch (MsalUiRequiredException ex) when (allowInteractive)
        {
            log.Info($"Tiha prijava ni uspela ({ex.ErrorCode}), odpiram prijavno okno.");
            try
            {
                var result = await app.AcquireTokenInteractive(scopes).WithAccount(PublicClientApplication.OperatingSystemAccount).ExecuteAsync(cancellationToken);
                return result.AccessToken;
            }
            catch (MsalException inner)
            {
                log.Info($"Prijava z Entra ID ni uspela ({inner.ErrorCode}: {inner.Message}).");
                return null;
            }
        }
        catch (MsalException ex)
        {
            log.Info($"Prijava z Entra ID ni uspela ({ex.ErrorCode}: {ex.Message}).");
            return null;
        }
    }

    private static IntPtr ParentWindow() => OperatingSystem.IsWindows() ? NativeMethods.GetForegroundWindow() : IntPtr.Zero;

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
    }
}
