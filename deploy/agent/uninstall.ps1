#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Odstrani SignetMail agenta (task in datoteke v Program Files).

.DESCRIPTION
    Podpisov v %APPDATA%\Microsoft\Signatures uporabnikov ne briše,
    da uporabniki po odstranitvi ne ostanejo brez podpisa.
#>
[CmdletBinding()]
param(
    [string] $InstallDirectory = (Join-Path $env:ProgramFiles 'SignetMail\Agent')
)

$ErrorActionPreference = 'Stop'

Unregister-ScheduledTask -TaskName 'SignetMail Agent' -TaskPath '\SignetMail\' -Confirm:$false -ErrorAction SilentlyContinue

if (Test-Path $InstallDirectory) {
    Remove-Item $InstallDirectory -Recurse -Force
}

Write-Host 'SignetMail agent odstranjen.'
