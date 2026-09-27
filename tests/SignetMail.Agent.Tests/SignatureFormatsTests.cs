using SignetMail.Agent.Outlook;

namespace SignetMail.Agent.Tests;

public sealed class SignatureFormatsTests
{
    [Fact]
    public void Rtf_escapes_control_characters_and_unicode()
    {
        var rtf = SignatureFormats.ToRtf(@"Ž {a}\b");

        Assert.StartsWith(@"{\rtf1", rtf);
        Assert.EndsWith("}", rtf);
        Assert.Contains(@"\u381?", rtf); // Ž = U+017D = 381
        Assert.Contains(@"\{a\}\\b", rtf);
    }

    [Fact]
    public void Rtf_converts_line_breaks_to_par()
    {
        var rtf = SignatureFormats.ToRtf("Ana\r\nNovak\nIT");

        Assert.Contains(@"Ana\par Novak\par IT", rtf);
    }

    [Fact]
    public void Rtf_is_pure_ascii()
    {
        var rtf = SignatureFormats.ToRtf("Špela Žužek-Čeh — € 😀");

        Assert.All(rtf, c => Assert.True(c < 0x80, $"Znak U+{(int)c:X4} ni ASCII"));
    }

    [Fact]
    public void Html_document_declares_utf8_and_contains_fragment()
    {
        var html = SignatureFormats.ToHtmlDocument("<table><tr><td>Čeh</td></tr></table>");

        Assert.Contains("charset=utf-8", html);
        Assert.Contains("<body>\r\n<table><tr><td>Čeh</td></tr></table>\r\n</body>", html);
    }

    [Theory]
    [InlineData("SignetMail", "SignetMail")]
    [InlineData("Signet: Mail/Reply?", "Signet MailReply")]
    [InlineData("  ime.  ", "ime")]
    [InlineData("<>:\"/\\|?*", "SignetMail")]
    public void Safe_file_name_removes_invalid_characters(string input, string expected)
    {
        Assert.Equal(expected, SignatureFormats.SafeFileName(input));
    }
}
