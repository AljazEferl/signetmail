using System.Security.Cryptography.X509Certificates;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using SignetMail.Core.Models;

namespace SignetMail.Api.Users;

/// <summary>
/// Bere uporabnike iz Entra ID prek Microsoft Graph.
/// Aplikacija se prijavi s certifikatom (ne s client secretom) in potrebuje
/// aplikacijsko pravico <c>User.Read.All</c> z admin consentom.
/// </summary>
public sealed class GraphUserSource : IUserSource
{
    private static readonly string[] SelectFields =
    [
        "id", "userPrincipalName", "onPremisesSamAccountName", "accountEnabled",
        "displayName", "givenName", "surname", "jobTitle", "department", "companyName",
        "officeLocation", "mail", "mobilePhone", "businessPhones", "onPremisesExtensionAttributes",
    ];

    private readonly GraphServiceClient _client;

    public GraphUserSource(IOptions<SignetMailOptions> options)
    {
        var graph = options.Value.Graph;
        if (string.IsNullOrWhiteSpace(graph.TenantId) || string.IsNullOrWhiteSpace(graph.ClientId))
        {
            throw new InvalidOperationException("SignetMail:Graph:TenantId in SignetMail:Graph:ClientId morata biti nastavljena.");
        }

        TokenCredential credential = new ClientCertificateCredential(graph.TenantId, graph.ClientId, LoadCertificate(graph));
        _client = new GraphServiceClient(credential, ["https://graph.microsoft.com/.default"]);
    }

    public async Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var firstPage = await _client.Users.GetAsync(request =>
        {
            request.QueryParameters.Select = SelectFields;
            request.QueryParameters.Top = 999;
        }, cancellationToken);

        var result = new List<UserProfile>();
        if (firstPage is null)
        {
            return result;
        }

        var iterator = PageIterator<User, UserCollectionResponse>.CreatePageIterator(_client, firstPage, user =>
        {
            // Onemogočeni računi in računi brez UPN ne dobijo podpisa.
            if (user.AccountEnabled == true && user.Id is not null && user.UserPrincipalName is not null)
            {
                result.Add(Map(user));
            }

            return true;
        });

        await iterator.IterateAsync(cancellationToken);
        return result;
    }

    private static UserProfile Map(User user) => new()
    {
        Id = user.Id!,
        UserPrincipalName = user.UserPrincipalName!,
        SamAccountName = user.OnPremisesSamAccountName,
        DisplayName = user.DisplayName ?? "",
        GivenName = user.GivenName,
        Surname = user.Surname,
        JobTitle = user.JobTitle,
        Department = user.Department,
        CompanyName = user.CompanyName,
        OfficeLocation = user.OfficeLocation,
        Mail = user.Mail,
        MobilePhone = user.MobilePhone,
        BusinessPhone = user.BusinessPhones?.FirstOrDefault(),
        Extensions = MapExtensions(user.OnPremisesExtensionAttributes),
    };

    private static Dictionary<string, string> MapExtensions(OnPremisesExtensionAttributes? attributes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (attributes is null)
        {
            return result;
        }

        string?[] values =
        [
            attributes.ExtensionAttribute1, attributes.ExtensionAttribute2, attributes.ExtensionAttribute3,
            attributes.ExtensionAttribute4, attributes.ExtensionAttribute5, attributes.ExtensionAttribute6,
            attributes.ExtensionAttribute7, attributes.ExtensionAttribute8, attributes.ExtensionAttribute9,
            attributes.ExtensionAttribute10, attributes.ExtensionAttribute11, attributes.ExtensionAttribute12,
            attributes.ExtensionAttribute13, attributes.ExtensionAttribute14, attributes.ExtensionAttribute15,
        ];

        for (var i = 0; i < values.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(values[i]))
            {
                result[$"ext{i + 1}"] = values[i]!;
            }
        }

        return result;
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
