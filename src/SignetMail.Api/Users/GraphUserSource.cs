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
        "officeLocation", "mail", "mobilePhone", "businessPhones", "faxNumber", "onPremisesExtensionAttributes",
        "streetAddress", "city", "postalCode", "state", "country",
    ];

    private readonly GraphClientProvider _graph;

    public GraphUserSource(GraphClientProvider graph) => _graph = graph;

    public async Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var client = _graph.Client;
        var firstPage = await client.Users.GetAsync(request =>
        {
            request.QueryParameters.Select = SelectFields;
            request.QueryParameters.Top = 999;
        }, cancellationToken);

        var result = new List<UserProfile>();
        if (firstPage is null)
        {
            return result;
        }

        var iterator = PageIterator<User, UserCollectionResponse>.CreatePageIterator(client, firstPage, user =>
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
        Fax = user.FaxNumber,
        StreetAddress = user.StreetAddress,
        City = user.City,
        PostalCode = user.PostalCode,
        State = user.State,
        Country = user.Country,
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
}
