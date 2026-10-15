#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Namesti SignetMail agenta na računalnik.

.DESCRIPTION
    Skopira SignetMail.Agent.exe in konfiguracijo v Program Files ter ustvari
    Scheduled Task, ki se za vsakega prijavljenega uporabnika zažene:
      - ob prijavi (z zamikom 1 min)
      - nato vsake 4 ure (z naključnim zamikom do 15 min)
    Task teče v kontekstu uporabnika (brez admin pravic), ker piše v njegov %APPDATA% in HKCU.

    Uporabno ročno, prek GPO startup skripte ali kot Intune Win32 app
    (install: powershell -ExecutionPolicy Bypass -File install.ps1 -ApiUrl https://...).

.PARAMETER SourceDirectory
    Mapa z objavljenim SignetMail.Agent.exe (privzeto mapa te skripte).

.PARAMETER ApiUrl
    Če je podan, se zapiše v signetmail-agent.json kot apiBaseUrl.

.PARAMETER Auth
    Prijava agenta: auto (privzeto: Entra ID, sicer Kerberos), entra (naprave, pridružene Entra ID, ali gostovan
    strežnik) ali kerberos (samo domena). Zapiše se v signetmail-agent.json.

.EXAMPLE
    .\install.ps1 -ApiUrl https://signetmail.example.local/
#>
[CmdletBinding()]
param(
    [string] $SourceDirectory = $PSScriptRoot,
    [string] $ApiUrl,
    [ValidateSet('auto', 'entra', 'kerberos')]
    [string] $Auth,
    [string] $InstallDirectory = (Join-Path $env:ProgramFiles 'SignetMail\Agent'),
    [int] $RepeatHours = 4
)

$ErrorActionPreference = 'Stop'
$TaskName = 'SignetMail Agent'
$ExeName = 'SignetMail.Agent.exe'
$ConfigName = 'signetmail-agent.json'

$sourceExe = Join-Path $SourceDirectory $ExeName
if (-not (Test-Path $sourceExe)) {
    throw "Ne najdem $sourceExe. Najprej: dotnet publish src/SignetMail.Agent -c Release -r win-x64"
}

# 1. Datoteke
New-Item -ItemType Directory -Path $InstallDirectory -Force | Out-Null
Copy-Item $sourceExe -Destination $InstallDirectory -Force

$sourceConfig = Join-Path $SourceDirectory $ConfigName
$targetConfig = Join-Path $InstallDirectory $ConfigName
if ((Test-Path $sourceConfig) -and -not (Test-Path $targetConfig)) {
    # Obstoječe konfiguracije ob nadgradnji ne povozimo.
    Copy-Item $sourceConfig -Destination $targetConfig
}

if ($ApiUrl -or $Auth) {
    $config = if (Test-Path $targetConfig) { Get-Content $targetConfig -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
    if ($ApiUrl) { $config | Add-Member -NotePropertyName apiBaseUrl -NotePropertyValue $ApiUrl -Force }
    if ($Auth) { $config | Add-Member -NotePropertyName auth -NotePropertyValue $Auth -Force }
    $config | ConvertTo-Json | Set-Content -Path $targetConfig -Encoding UTF8
}

# 2. Scheduled Task za vse uporabnike (skupina BUILTIN\Users po SID, deluje na vseh jezikih Windows)
$exePath = Join-Path $InstallDirectory $ExeName
$action = New-ScheduledTaskAction -Execute $exePath -WorkingDirectory $InstallDirectory

# Ob prijavi z zamikom 1 min, da se omrežje in Kerberos vzpostavita.
$atLogon = New-ScheduledTaskTrigger -AtLogOn
$atLogon.Delay = 'PT1M'

# Periodično, z naključnim zamikom, da vsi računalniki ne kličejo API-ja ob isti uri.
$repeat = New-ScheduledTaskTrigger -Once -At (Get-Date).Date `
    -RepetitionInterval (New-TimeSpan -Hours $RepeatHours) `
    -RandomDelay (New-TimeSpan -Minutes 15)

$principal = New-ScheduledTaskPrincipal -GroupId 'S-1-5-32-545' -RunLevel Limited

$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -StartWhenAvailable `
    -ExecutionTimeLimit (New-TimeSpan -Minutes 5) `
    -MultipleInstances IgnoreNew

Register-ScheduledTask -TaskName $TaskName -TaskPath '\SignetMail\' `
    -Action $action -Trigger $atLogon, $repeat -Principal $principal -Settings $settings `
    -Description 'Posodablja e-poštne podpise v Outlooku iz SignetMail API-ja.' -Force | Out-Null

Write-Host "SignetMail agent nameščen v $InstallDirectory, task '\SignetMail\$TaskName' ustvarjen."
Write-Host "Dnevnik uporabnika: %LOCALAPPDATA%\SignetMail\agent.log"
