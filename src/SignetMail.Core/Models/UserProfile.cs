namespace SignetMail.Core.Models;

/// <summary>
/// Podatki o uporabniku, kot jih dobimo iz Entra ID / AD.
/// Podpis nikoli ne vsebuje ročno vpisanih podatkov — vse pride od tu.
/// </summary>
public sealed record UserProfile
{
    /// <summary>Entra ID object id (oid).</summary>
    public required string Id { get; init; }

    public required string UserPrincipalName { get; init; }

    /// <summary>On-prem sAMAccountName, za prijavo agenta prek Kerberosa (DOMENA\uporabnik).</summary>
    public string? SamAccountName { get; init; }

    public string DisplayName { get; init; } = "";
    public string? GivenName { get; init; }
    public string? Surname { get; init; }
    public string? JobTitle { get; init; }
    public string? Department { get; init; }
    public string? CompanyName { get; init; }
    public string? OfficeLocation { get; init; }
    public string? Mail { get; init; }
    public string? MobilePhone { get; init; }
    public string? BusinessPhone { get; init; }
    public string? Fax { get; init; }

    // Naslov osebe (Entra: streetAddress, city, postalCode, state, country) — za podpise po poslovalnicah.
    public string? StreetAddress { get; init; }
    public string? City { get; init; }
    public string? PostalCode { get; init; }
    public string? State { get; init; }
    public string? Country { get; init; }

    /// <summary>Javna povezava na vizitko (.vcf); nastavi jo strežnik ob izrisu podpisa (ne pride iz imenika).</summary>
    public string? VcardUrl { get; init; }

    /// <summary>Polja, ki jih je uporabnik izpolnil sam (v predlogi <c>user.my.&lt;ključ&gt;</c>); nastavi jih strežnik.</summary>
    public IReadOnlyDictionary<string, string> Personal { get; init; } = new Dictionary<string, string>();

    /// <summary>extensionAttribute1–15 iz AD, ključi "ext1" … "ext15".</summary>
    public IReadOnlyDictionary<string, string> Extensions { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Entra ID object id-ji skupin, katerih član je uporabnik (vključno z gnezdenimi). Napolni jih sinhronizacija imenika,
    /// in sicer samo za skupine, ki jih uporabljajo pravila ali kampanje.
    /// </summary>
    public IReadOnlyList<string> GroupIds { get; init; } = [];
}
