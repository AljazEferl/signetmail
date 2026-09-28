# Preveri vse PowerShell skripte v deploy/: sintaksa + suhi preizkus transportnega pravila.
$ErrorActionPreference = 'Stop'
$failed = $false

foreach ($file in Get-ChildItem -Path deploy -Recurse -Filter *.ps1) {
    $tokens = $null; $errors = $null
    [System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors) | Out-Null
    if ($errors.Count) {
        $failed = $true
        foreach ($e in $errors) { Write-Host "::error file=$($file.FullName),line=$($e.Extent.StartLineNumber)::$($e.Message)" }
    }
    else { Write-Host "OK  $($file.FullName)" }
}

$rule = ./deploy/exchange/Set-SignetMailTransportRule.ps1 -ShowParameters -SenderGroup pilot@primer.si -ExternalOnly
if ($rule.ExceptIfHeaderMatchesMessageHeader -ne 'X-SignetMail') { $failed = $true; Write-Host '::error::Pravilo nima izjeme za glavo X-SignetMail' }
if ($rule.ApplyHtmlDisclaimerFallbackAction -ne 'Ignore') { $failed = $true; Write-Host '::error::FallbackAction ni Ignore' }
if ($rule.SentToScope -ne 'NotInOrganization' -or $rule.FromMemberOf -ne 'pilot@primer.si') { $failed = $true; Write-Host '::error::ExternalOnly/SenderGroup se ne preslikata' }

$bad = Join-Path ([IO.Path]::GetTempPath()) 'signetmail-bad.html'
'<b>%%DisplayName%%</b> %%PhoneNumber%%' | Set-Content $bad
try { ./deploy/exchange/Set-SignetMailTransportRule.ps1 -ShowParameters -DisclaimerHtmlPath $bad | Out-Null; $failed = $true; Write-Host '::error::Neznan žeton ni bil zavrnjen' }
catch { Write-Host 'OK  neznan žeton zavrnjen' }

if ($failed) { exit 1 }
