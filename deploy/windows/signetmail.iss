; Namestitveni program SignetMail za Windows Server (Inno Setup 6).
; Gradnja (CI): iscc /DAppVersion=1.0.0 /DSourceDir=..\..\artifacts\server deploy\windows\signetmail.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\artifacts\server"
#endif

[Setup]
AppId={{6F1B7C2E-5A44-4E0B-9B2D-3C1F5A7D9E10}
AppName=SignetMail
AppVersion={#AppVersion}
AppPublisher=SignetMail
AppPublisherURL=https://signetmail.si
DefaultDirName={autopf}\SignetMail
DefaultGroupName=SignetMail
OutputDir=..\..\artifacts
OutputBaseFilename=SignetMail-Setup
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
WizardStyle=modern
LicenseFile=..\..\LICENSE
UninstallDisplayName=SignetMail

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; Izključi morebitne .pdb (dvojna zaščita, tudi če bi jih gradnja po pomoti ustvarila).
Source: "{#SourceDir}\*"; Excludes: "*.pdb"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "Configure-SignetMail.ps1"; DestDir: "{app}"; Flags: ignoreversion

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Configure-SignetMail.ps1"" -InstallDir ""{app}"" -Uninstall"; Flags: runhidden; RunOnceId: "RemoveService"

[Code]
var
  Page: TInputQueryWizardPage;
  TlsPage: TInputFileWizardPage;
  PasswordPage: TInputQueryWizardPage;

procedure InitializeWizard;
begin
  Page := CreateInputQueryPage(wpLicense, 'Strežnik in Microsoft Entra ID',
    'Podatke najdete v Entra admin centru (App registrations → SignetMail).',
    'Server and Microsoft Entra ID details (Entra admin center → App registrations → SignetMail).');
  Page.Add('Host name (e.g. signetmail.company.com):', False);
  Page.Add('Directory (tenant) ID:', False);
  Page.Add('Application (client) ID:', False);
  Page.Add('Portal owner (your e-mail / UPN):', False);

  TlsPage := CreateInputFilePage(Page.ID, 'HTTPS certificate',
    'Outlook and Entra require a trusted HTTPS certificate for the host name.',
    'Select a .pfx file (certificate with private key).');
  TlsPage.Add('PFX file:', 'PFX files|*.pfx;*.p12|All files|*.*', '.pfx');

  PasswordPage := CreateInputQueryPage(TlsPage.ID, 'Certificate password', 'Password of the .pfx file (may be empty).', '');
  PasswordPage.Add('PFX password:', True);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = Page.ID then
  begin
    if (Trim(Page.Values[0]) = '') or (Trim(Page.Values[1]) = '') or (Trim(Page.Values[2]) = '') or (Trim(Page.Values[3]) = '') then
    begin
      MsgBox('Please fill in all fields.', mbError, MB_OK);
      Result := False;
    end;
  end
  else if CurPageID = TlsPage.ID then
  begin
    if not FileExists(TlsPage.Values[0]) then
    begin
      MsgBox('Select an existing .pfx file.', mbError, MB_OK);
      Result := False;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Params: String;
begin
  if CurStep = ssPostInstall then
  begin
    Params := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}') + '\Configure-SignetMail.ps1"' +
      ' -InstallDir "' + ExpandConstant('{app}') + '"' +
      ' -HostName "' + Trim(Page.Values[0]) + '"' +
      ' -EntraTenantId "' + Trim(Page.Values[1]) + '"' +
      ' -EntraClientId "' + Trim(Page.Values[2]) + '"' +
      ' -PortalOwner "' + Trim(Page.Values[3]) + '"' +
      ' -TlsPfx "' + TlsPage.Values[0] + '"' +
      ' -TlsPfxPassword "' + PasswordPage.Values[0] + '"';
    if not Exec('powershell.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
      MsgBox('The service could not be configured (code ' + IntToStr(ResultCode) + '). Run Configure-SignetMail.ps1 manually from ' +
        ExpandConstant('{app}') + ' and see the documentation.', mbError, MB_OK);
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 +
      'Next: upload %ProgramData%\SignetMail\certs\graph.cer to Entra (Certificates & secrets) and open https://' + Page.Values[0] + '/portal/';
end;
