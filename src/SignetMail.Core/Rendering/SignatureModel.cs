using SignetMail.Core.Models;

namespace SignetMail.Core.Rendering;

/// <summary>
/// Pretvori <see cref="UserProfile"/> in organizacijske nastavitve v navaden slovar,
/// ki ga dobi Liquid predloga kot <c>user</c> in <c>org</c>.
/// </summary>
/// <remarks>
/// Prazni nizi se pretvorijo v <c>null</c>: v Liquidu je prazen niz "resničen",
/// zato bi <c>{% if user.mobilePhone %}</c> sicer izpisal prazno vrstico.
/// </remarks>
internal static class SignatureModel
{
    public static Dictionary<string, object?> FromUser(UserProfile user)
    {
        var ext = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in user.Extensions)
        {
            if (Clean(value) is { } clean)
            {
                ext[key] = clean;
            }
        }

        var my = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in user.Personal)
        {
            if (Clean(value) is { } clean)
            {
                my[key] = clean;
            }
        }

        return new Dictionary<string, object?>
        {
            ["my"] = my,
            ["id"] = user.Id,
            ["upn"] = user.UserPrincipalName,
            ["displayName"] = Clean(user.DisplayName),
            ["givenName"] = Clean(user.GivenName),
            ["surname"] = Clean(user.Surname),
            ["jobTitle"] = Clean(user.JobTitle),
            ["department"] = Clean(user.Department),
            ["companyName"] = Clean(user.CompanyName),
            ["officeLocation"] = Clean(user.OfficeLocation),
            ["mail"] = Clean(user.Mail),
            ["mobilePhone"] = Clean(user.MobilePhone),
            ["businessPhone"] = Clean(user.BusinessPhone),
            ["fax"] = Clean(user.Fax),
            ["streetAddress"] = Clean(user.StreetAddress),
            ["city"] = Clean(user.City),
            ["postalCode"] = Clean(user.PostalCode),
            ["state"] = Clean(user.State),
            ["country"] = Clean(user.Country),
            ["vcardUrl"] = Clean(user.VcardUrl),
            ["ext"] = ext,
        };
    }

    public static Dictionary<string, object?> FromOrganization(IReadOnlyDictionary<string, string>? organization)
    {
        var result = new Dictionary<string, object?>();
        if (organization is null)
        {
            return result;
        }

        foreach (var (key, value) in organization)
        {
            result[key] = Clean(value);
        }

        return result;
    }

    internal static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
