using System.Security.Cryptography.X509Certificates;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Graph;

namespace SignetMail.Api.Users;

/// <summary>Skupni odjemalec Microsoft Graph (prijava s certifikatom) za uporabnike in skupine.</summary>
public sealed class GraphClientProvider
{
    public GraphClientProvider(IOptions<SignetMailOptions> options)
    {
        var graph = options.Value.Graph;
        if (string.IsNullOrWhiteSpace(graph.TenantId) || string.IsNullOrWhiteSpace(graph.ClientId))
        {
            throw new InvalidOperationException("SignetMail:Graph:TenantId in SignetMail:Graph:ClientId morata biti nastavljena.");
        }

        TokenCredential credential = new ClientCertificateCredential(graph.TenantId, graph.ClientId, LoadCertificate(graph));
        Client = new GraphServiceClient(credential, ["https://graph.microsoft.com/.default"]);
    }

    public GraphServiceClient Client { get; }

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
