using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SignetMail.Agent.Outlook;

/// <summary>Nastavitve klasičnega Outlooka, ki jih agent upravlja.</summary>
internal interface IOutlookSettings
{
    /// <summary>Polna pot do mape s podpisi za trenutnega uporabnika.</summary>
    string GetSignaturesDirectory();

    void SetDefaultSignatures(string newSignatureName, string replySignatureName);

    void DisableRoamingSignatures();
}

/// <summary>
/// Branje in pisanje v HKCU. Vse vrednosti so na uporabniku, zato agent ne rabi admin pravic.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsOutlookSettings(string officeVersion) : IOutlookSettings
{
    private string OfficeKey => $@"Software\Microsoft\Office\{officeVersion}";

    public string GetSignaturesDirectory()
    {
        // Ime mape je lahko lokalizirano glede na jezik Outlooka; Office ga zapiše v Common\General\Signatures.
        using var general = Registry.CurrentUser.OpenSubKey($@"{OfficeKey}\Common\General");
        var folderName = general?.GetValue("Signatures") as string;
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = "Signatures";
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Microsoft", folderName);
    }

    public void SetDefaultSignatures(string newSignatureName, string replySignatureName)
    {
        using var mail = Registry.CurrentUser.CreateSubKey($@"{OfficeKey}\Common\MailSettings");
        mail.SetValue("NewSignature", SignatureFormats.SafeFileName(newSignatureName), RegistryValueKind.ExpandString);
        mail.SetValue("ReplySignature", SignatureFormats.SafeFileName(replySignatureName), RegistryValueKind.ExpandString);
    }

    public void DisableRoamingSignatures()
    {
        // Brez tega klasični Outlook podpise sinhronizira iz nabiralnika in lahko prepiše naše datoteke.
        using var setup = Registry.CurrentUser.CreateSubKey($@"{OfficeKey}\Outlook\Setup");
        setup.SetValue("DisableRoamingSignaturesTemporaryToggle", 1, RegistryValueKind.DWord);
    }
}
