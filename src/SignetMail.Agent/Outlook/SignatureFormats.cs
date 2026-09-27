using System.Text;

namespace SignetMail.Agent.Outlook;

/// <summary>Pretvorbe v formate, ki jih klasični Outlook bere iz mape Signatures.</summary>
internal static class SignatureFormats
{
    /// <summary>
    /// Ovije HTML fragment v celoten dokument z UTF-8 kodiranjem,
    /// sicer Outlook šumnike prebere v napačni kodni strani.
    /// </summary>
    public static string ToHtmlDocument(string fragment) =>
        "<html>\r\n<head>\r\n"
        + "<meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">\r\n"
        + "<meta name=\"Generator\" content=\"SignetMail\">\r\n"
        + "</head>\r\n<body>\r\n"
        + fragment
        + "\r\n</body>\r\n</html>\r\n";

    /// <summary>
    /// Preprost RTF iz tekstovne verzije (za sporočila v RTF formatu).
    /// Znaki izven ASCII gredo kot <c>\uN?</c>, zato č, š, ž delujejo ne glede na kodno stran.
    /// </summary>
    public static string ToRtf(string text)
    {
        var sb = new StringBuilder(@"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fswiss Arial;}}\f0\fs20 ");

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(@"\par ");
            }

            foreach (var c in lines[i])
            {
                switch (c)
                {
                    case '\\' or '{' or '}':
                        sb.Append('\\').Append(c);
                        break;
                    case '\t':
                        sb.Append(@"\tab ");
                        break;
                    case < (char)0x80:
                        sb.Append(c);
                        break;
                    default:
                        // RTF zahteva predznačeno 16-bitno število; '?' je nadomestek za stare bralnike.
                        sb.Append(@"\u").Append((short)c).Append('?');
                        break;
                }
            }
        }

        return sb.Append('}').ToString();
    }

    /// <summary>Odstrani znake, ki niso dovoljeni v imenu datoteke.</summary>
    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var cleaned = new string(name.Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "SignetMail" : cleaned;
    }
}
