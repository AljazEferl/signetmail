using System.Security.Cryptography.X509Certificates;
using System.Collections.Concurrent;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using SignetMail.Api.Tenancy;

namespace SignetMail.Api.Users;

/// <summary>
/// Odjemalec Microsoft Graph (prijava s certifikatom) za uporabnike in skupine. <see cref="Client"/> vrne odjemalca za
/// Entra imenik TRENUTNEGA najemnika: ista (večnajemniška) aplikacija se s certifikatom prijavi v imenik vsake stranke,
/// ki je dala administratorsko soglasje.
/// </summary>
public sealed class GraphClientProvider
{
    private readonly GraphOptions _graph;
    private readonly X509Certificate2 _certificate;
    private readonly TenantContext _tenants;
    private readonly TenantStore _store;
    private readonly ConcurrentDictionary<string, GraphServiceClient> _clients = new(StringComparer.OrdinalIgnoreCase);

    public GraphClientProvider(IOptions<SignetMailOptions> options, TenantContext tenants, TenantStore store)
    {
        _graph = options.Value.Graph;
        _tenants = tenants;
        _store = store;
        if (string.IsNullOrWhiteSpace(_graph.ClientId))
        {
            throw new InvalidOperationException("SignetMail:Graph:ClientId mora biti nastavljen.");
        }

        if (!tenants.MultiTenant && string.IsNullOrWhiteSpace(_graph.TenantId))
        {
            throw new InvalidOperationException("SignetMail:Graph:TenantId in SignetMail:Graph:ClientId morata biti nastavljena.");
        }

        _certificate = LoadCertificate(_graph);
    }

    /// <summary>Graph odjemalec za imenik trenutnega najemnika (če najemnik nima Entra ID, velja SignetMail:Graph:TenantId).</summary>
    public GraphServiceClient Client => ClientFor(EntraTenantOfCurrent());

    public GraphServiceClient ClientFor(string entraTenantId) => _clients.GetOrAdd(entraTenantId, tid =>
        new GraphServiceClient(new ClientCertificateCredential(tid, _graph.ClientId, _certificate), ["https://graph.microsoft.com/.default"]));

    private string EntraTenantOfCurrent()
    {
        var info = _store.Get(_tenants.CurrentId);
        if (!string.IsNullOrWhiteSpace(info?.EntraTenantId))
        {
            return info.EntraTenantId;
        }

        if (!string.IsNullOrWhiteSpace(_graph.TenantId))
        {
            return _graph.TenantId;
        }

        throw new InvalidOperationException("Najemnik nima povezanega Entra imenika.");
    }

    private static X509Certificate2 LoadCertificate(GraphOptions graph)
    {
        if (!string.IsNullOrWhiteSpace(graph.CertificatePath))
        {
            return X509CertificateLoader.LoadPkcs12FromFile(graph.CertificatePath, graph.CertificatePassword);
        }

        if (!string.IsNullOrWhiteSpace(graph.CertificateThumbprint))
        {
            foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
            {
                using var store = new X509Store(StoreName.My, location);
                store.Open(OpenFlags.ReadOnly);
                var match = store.Certificates.Find(X509FindType.FindByThumbprint, graph.CertificateThumbprint, validOnly: false);
                if (match.Count > 0)
                {
                    return match[0];
                }
            }

            throw new InvalidOperationException($"Certifikata z odtisom {graph.CertificateThumbprint} ni v shrambi My.");
        }

        throw new InvalidOperationException("Nastavi SignetMail:Graph:CertificatePath ali SignetMail:Graph:CertificateThumbprint.");
    }
}
