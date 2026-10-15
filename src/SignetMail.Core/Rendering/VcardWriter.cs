using System.Text;
using SignetMail.Core.Models;

namespace SignetMail.Core.Rendering;

/// <summary>Vizitka (vCard 3.0) iz podatkov imenika in organizacije, za povezavo "Dodaj v stike" v podpisu.</summary>
public static class VcardWriter
{
    public static string Write(UserProfile user, IReadOnlyDictionary<string, string>? organization)
    {
        string? Org(string key) => organization is not null && organization.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        var builder = new StringBuilder();
        void Line(string name, string? value)
        {
            if (value is not null) builder.Append(name).Append(':').Append(value).Append("\r\n");
        }

        builder.Append("BEGIN:VCARD\r\nVERSION:3.0\r\n");
        Line("N", $"{Escape(Clean(user.Surname) ?? "")};{Escape(Clean(user.GivenName) ?? "")};;;");
        Line("FN", Escape(Clean(user.DisplayName) ?? user.UserPrincipalName));
        Line("ORG", Escape(Clean(user.CompanyName) ?? Org("name")) is { } company ? company + (Clean(user.Department) is { } d ? ";" + Escape(d) : "") : null);
        Line("TITLE", Escape(Clean(user.JobTitle)));
        Line("TEL;TYPE=WORK,VOICE", Escape(Clean(user.BusinessPhone)));
        Line("TEL;TYPE=CELL", Escape(Clean(user.MobilePhone)));
        Line("TEL;TYPE=WORK,FAX", Escape(Clean(user.Fax)));
        Line("EMAIL;TYPE=INTERNET,WORK", Escape(Clean(user.Mail) ?? user.UserPrincipalName));
        if (user.StreetAddress is not null || user.City is not null || user.PostalCode is not null || user.Country is not null)
        {
            Line("ADR;TYPE=WORK", $";;{Escape(Clean(user.StreetAddress) ?? "")};{Escape(Clean(user.City) ?? "")};{Escape(Clean(user.State) ?? "")};{Escape(Clean(user.PostalCode) ?? "")};{Escape(Clean(user.Country) ?? "")}");
        }
        else if (Org("address") is { } address)
        {
            Line("LABEL;TYPE=WORK", Escape(address));
        }

        Line("URL", Escape(Org("websiteUrl")));
        builder.Append("END:VCARD\r\n");
        return builder.ToString();
    }

    /// <summary>vCard: \\, ;, , in nova vrstica morajo biti ubežni.</summary>
    private static string? Escape(string? value) => value?
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r\n", "\\n", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal);
}
