using System.Text.Json.Nodes;
using SignetMail.Api.Users;
using SignetMail.Core.Models;

namespace SignetMail.Api.Google;

/// <summary>
/// Uporabniki iz Google Workspace (Admin SDK Directory API). Servisni račun z domain-wide delegation
/// nastopa kot super admin (<c>Google:AdminEmail</c>); potrebuje scope <c>admin.directory.user.readonly</c>.
/// Suspendirani in arhivirani računi ne dobijo podpisa.
/// </summary>
public sealed class GoogleUserSource(GoogleApi google) : IUserSource
{
    private const string Fields =
        "nextPageToken,users(id,primaryEmail,suspended,archived,name(givenName,familyName,fullName),organizations,phones,locations,customSchemas)";

    public async Task<IReadOnlyList<UserProfile>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var result = new List<UserProfile>();
        string? pageToken = null;
        do
        {
            var url = "https://admin.googleapis.com/admin/directory/v1/users?customer=my_customer&maxResults=500&projection=full" +
                      $"&fields={Uri.EscapeDataString(Fields)}" +
                      (pageToken is null ? "" : $"&pageToken={Uri.EscapeDataString(pageToken)}");
            var page = await google.GetAsync(url, GoogleApi.ScopeUsers, google.AdminEmail, cancellationToken);
            foreach (var user in page["users"]?.AsArray() ?? new JsonArray())
            {
                if (user is JsonObject obj && Map(obj) is { } profile)
                {
                    result.Add(profile);
                }
            }

            pageToken = page["nextPageToken"]?.ToString();
        }
        while (!string.IsNullOrEmpty(pageToken));

        return result;
    }

    internal static UserProfile? Map(JsonObject user)
    {
        var id = user["id"]?.ToString();
        var email = user["primaryEmail"]?.ToString();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(email)
            || user["suspended"]?.GetValue<bool>() == true || user["archived"]?.GetValue<bool>() == true)
        {
            return null;
        }

        var organization = Primary(user["organizations"]);
        var location = Primary(user["locations"]);
        return new UserProfile
        {
            Id = id,
            UserPrincipalName = email,
            DisplayName = user["name"]?["fullName"]?.ToString() ?? "",
            GivenName = user["name"]?["givenName"]?.ToString(),
            Surname = user["name"]?["familyName"]?.ToString(),
            JobTitle = organization?["title"]?.ToString(),
            Department = organization?["department"]?.ToString(),
            CompanyName = organization?["name"]?.ToString(),
            OfficeLocation = FirstNonEmpty(organization?["location"]?.ToString(), location?["buildingId"]?.ToString(), location?["area"]?.ToString()),
            Mail = email,
            MobilePhone = Phone(user["phones"], "mobile"),
            BusinessPhone = Phone(user["phones"], "work"),
            Fax = Phone(user["phones"], "work_fax"),
            StreetAddress = WorkAddress(user["addresses"])?["streetAddress"]?.ToString(),
            City = WorkAddress(user["addresses"])?["locality"]?.ToString(),
            PostalCode = WorkAddress(user["addresses"])?["postalCode"]?.ToString(),
            State = WorkAddress(user["addresses"])?["region"]?.ToString(),
            Country = WorkAddress(user["addresses"])?["country"]?.ToString(),
            Extensions = Extensions(user["customSchemas"]),
        };
    }

    private static JsonNode? Primary(JsonNode? items) =>
        items is JsonArray array
            ? array.FirstOrDefault(i => i?["primary"]?.GetValue<bool>() == true) ?? array.FirstOrDefault()
            : null;

    private static JsonNode? WorkAddress(JsonNode? addresses) =>
        addresses is JsonArray array
            ? array.FirstOrDefault(a => string.Equals(a?["type"]?.ToString(), "work", StringComparison.OrdinalIgnoreCase)) ?? Primary(addresses)
            : null;

    private static string? Phone(JsonNode? phones, string type) =>
        phones is JsonArray array
            ? array.FirstOrDefault(p => string.Equals(p?["type"]?.ToString(), type, StringComparison.OrdinalIgnoreCase))?["value"]?.ToString()
            : null;

    private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>Lastna polja (custom schemas) → ključ <c>shema_polje</c> (male črke), npr. extensions.podjetje_posebni_naslov.</summary>
    private static Dictionary<string, string> Extensions(JsonNode? schemas)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (schemas is not JsonObject schemaObject)
        {
            return result;
        }

        foreach (var (schema, fields) in schemaObject)
        {
            if (fields is not JsonObject fieldObject)
            {
                continue;
            }

            foreach (var (field, value) in fieldObject)
            {
                var text = value switch
                {
                    JsonValue v => v.ToString(),
                    JsonArray a => a.FirstOrDefault() is JsonObject first ? first["value"]?.ToString() : a.FirstOrDefault()?.ToString(),
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(text))
                {
                    result[$"{schema}_{field}".ToLowerInvariant()] = text;
                }
            }
        }

        return result;
    }
}

/// <summary>
/// Skupine iz Google Workspace. Potrebuje scope-a <c>admin.directory.group.readonly</c> in <c>admin.directory.group.member.readonly</c>.
/// Članstvo vključuje gnezdene skupine (includeDerivedMembership); člani so identificirani z Google user id.
/// </summary>
public sealed class GoogleGroupSource(GoogleApi google) : IGroupSource
{
    private const string Scopes = GoogleApi.ScopeGroups + " " + GoogleApi.ScopeGroupMembers;

    public async Task<IReadOnlyList<DirectoryGroup>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        var result = new List<DirectoryGroup>();
        string? pageToken = null;
        do
        {
            var url = "https://admin.googleapis.com/admin/directory/v1/groups?customer=my_customer&maxResults=200" +
                      (pageToken is null ? "" : $"&pageToken={Uri.EscapeDataString(pageToken)}");
            var page = await google.GetAsync(url, Scopes, google.AdminEmail, cancellationToken);
            foreach (var group in page["groups"]?.AsArray() ?? new JsonArray())
            {
                var id = group?["id"]?.ToString();
                var name = FirstNonEmpty(group?["name"]?.ToString(), group?["email"]?.ToString());
                if (!string.IsNullOrWhiteSpace(id) && name is not null)
                {
                    result.Add(new DirectoryGroup(id, name));
                }
            }

            pageToken = page["nextPageToken"]?.ToString();
        }
        while (!string.IsNullOrEmpty(pageToken));

        return [.. result.OrderBy(g => g.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadMembershipsAsync(IReadOnlyCollection<string> groupIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var groupId in groupIds)
        {
            var members = new List<string>();
            string? pageToken = null;
            do
            {
                var url = $"https://admin.googleapis.com/admin/directory/v1/groups/{Uri.EscapeDataString(groupId)}/members?includeDerivedMembership=true&maxResults=200" +
                          (pageToken is null ? "" : $"&pageToken={Uri.EscapeDataString(pageToken)}");
                var page = await google.GetAsync(url, Scopes, google.AdminEmail, cancellationToken);
                foreach (var member in page["members"]?.AsArray() ?? new JsonArray())
                {
                    var id = member?["id"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(id) && string.Equals(member?["type"]?.ToString(), "USER", StringComparison.OrdinalIgnoreCase))
                    {
                        members.Add(id);
                    }
                }

                pageToken = page["nextPageToken"]?.ToString();
            }
            while (!string.IsNullOrEmpty(pageToken));

            result[groupId] = members;
        }

        return result;
    }

    private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
