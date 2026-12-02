using PhoneNumbers;

namespace SignetMail.Core.Rendering;

/// <summary>Oblika zapisa telefonske številke v podpisu.</summary>
public enum PhoneNumberStyle
{
    /// <summary>Mednarodno, npr. +386 40 333 444.</summary>
    International,

    /// <summary>Domače, npr. 040 333 444.</summary>
    National,

    /// <summary>E.164 brez presledkov, npr. +38640333444 (za povezave tel:).</summary>
    E164,
}

/// <summary>
/// Poenoti zapis telefonskih številk iz imenika. V AD oziroma Entra ID je zapis skoraj vedno mešan
/// ("040 333 444", "+386 40 333 444", "00386 40 333 444", "(040) 333-444"), podpisi pa to razliko razgalijo.
/// </summary>
/// <remarks>
/// Dve pravili, ki se ju držimo brezpogojno:
/// <list type="bullet">
/// <item>Če številke ni mogoče razbrati ali ni veljavna, se vrne <b>nespremenjena</b>. Nikoli ne ugibamo
/// manjkajoče omrežne skupine ali države — napačna številka v podpisu je slabša od neurejene.</item>
/// <item>V imenik ne pišemo; preoblikuje se samo izpis v podpisu.</item>
/// </list>
/// </remarks>
public static class PhoneFormatter
{
    private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

    /// <summary>Ime polja organizacije s privzeto državo (dvočrkovna oznaka ISO, npr. SI, AT, DE).</summary>
    public const string RegionField = "phoneRegion";

    /// <summary>
    /// Vrne številko v želeni obliki. <paramref name="region"/> je dvočrkovna oznaka države (ISO 3166-1 alpha-2)
    /// in je potrebna samo za številke brez predpone +; številka s + se razbere tudi brez nje.
    /// </summary>
    public static string Format(string? raw, PhoneNumberStyle style, string? region)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }

        var value = raw.Trim();

        try
        {
            var number = Util.Parse(value, NormalizeRegion(region));

            if (!Util.IsValidNumber(number))
            {
                return value;
            }

            return style switch
            {
                PhoneNumberStyle.National => National(number),
                PhoneNumberStyle.E164 => Util.Format(number, PhoneNumberFormat.E164),
                _ => Util.Format(number, PhoneNumberFormat.INTERNATIONAL),
            };
        }
        catch (NumberParseException)
        {
            // Besedilo namesto številke ("pokliči me"), manjkajoča država, nesmiselna dolžina …
            return value;
        }
    }

    /// <summary>
    /// Domači zapis. Knjižnica slovensko številko oblikuje kot "(01) 555 01 00", ker tak je uradni zapis,
    /// podjetja pa pišejo "01 555 01 00". Oklepaji okoli omrežne skupine so dejanska navada samo v
    /// načrtu +1 (ZDA, Kanada: "(202) 555-0114"), zato jih drugod odstranimo.
    /// </summary>
    private static string National(PhoneNumber number)
    {
        var national = Util.Format(number, PhoneNumberFormat.NATIONAL);

        if (number.CountryCode == 1)
        {
            return national;
        }

        return national.Replace("(", "", StringComparison.Ordinal)
            .Replace(")", "", StringComparison.Ordinal)
            .Replace("  ", " ", StringComparison.Ordinal)
            .Trim();
    }

    /// <summary>Oblika iz imena v predlogi; neznano ime pomeni mednarodni zapis.</summary>
    public static PhoneNumberStyle ParseStyle(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "national" or "domace" or "domaci" => PhoneNumberStyle.National,
        "e164" or "tel" => PhoneNumberStyle.E164,
        _ => PhoneNumberStyle.International,
    };

    private static string? NormalizeRegion(string? region) =>
        string.IsNullOrWhiteSpace(region) ? null : region.Trim().ToUpperInvariant();
}
