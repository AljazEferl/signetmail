<#
.SYNOPSIS
    Pripravi SignetMail za zagon v Dockerju na tem računalniku (Windows, Docker Desktop).

.DESCRIPTION
    - certs\https.pfx  razvojni certifikat za localhost (dotnet dev-certs, zaupanja vreden v Windows)
    - certs\graph.pfx  certifikat za branje imenika prek Microsoft Graph (zasebni ključ samo v tej datoteki)
    - certs\graph.cer  javni del -> Entra ID -> App registrations -> SignetMail -> Certificates & secrets -> Upload
    - .env             nastavitve za docker compose (gesla ustvari naključno)
    Ponoven zagon je varen: obstoječih certifikatov in gesel ne spreminja.

.EXAMPLE
    .\setup.ps1 -TenantId 11111111-... -ClientId 22222222-... -Owner ana.novak@signetmail.si
#>
param(
    [Parameter(Mandatory)][string]$TenantId,
    [Parameter(Mandatory)][string]$ClientId,
    [Parameter(Mandatory)][string]$Owner,
    [int]$Port = 8443
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force -Path certs | Out-Null

function New-RandomPassword {
    -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ })
}

# Obstoječe vrednosti iz .env ohranimo (gesla se morajo ujemati z že ustvarjenimi .pfx).
$envPath = Join-Path $PSScriptRoot '.env'
$values = [ordered]@{}
if (Test-Path $envPath) {
    foreach ($line in Get-Content $envPath) {
        if ($line -match '^\s*([A-Z_]+)=(.*)$') { $values[$Matches[1]] = $Matches[2] }
    }
}
if (-not $values['HTTPS_CERT_PASSWORD']) { $values['HTTPS_CERT_PASSWORD'] = New-RandomPassword }
if (-not $values['GRAPH_CERT_PASSWORD']) { $values['GRAPH_CERT_PASSWORD'] = New-RandomPassword }
$values['SIGNETMAIL_PORT'] = "$Port"
$values['ENTRA_TENANT_ID'] = $TenantId
$values['ENTRA_CLIENT_ID'] = $ClientId
$values['PORTAL_OWNER'] = $Owner

# 1. HTTPS za localhost
$httpsPfx = Join-Path $PSScriptRoot 'certs\https.pfx'
if (-not (Test-Path $httpsPfx)) {
    Write-Host 'Razvojni certifikat za localhost ...'
    dotnet dev-certs https --trust | Out-Null
    dotnet dev-certs https --export-path $httpsPfx --password $values['HTTPS_CERT_PASSWORD'] | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $httpsPfx)) { throw 'dotnet dev-certs ni uspel izvoziti certifikata.' }
}

# 2. Certifikat za Microsoft Graph
$graphPfx = Join-Path $PSScriptRoot 'certs\graph.pfx'
$graphCer = Join-Path $PSScriptRoot 'certs\graph.cer'
$newGraph = $false
if (-not (Test-Path $graphPfx)) {
    Write-Host 'Certifikat za Microsoft Graph ...'
    $cert = New-SelfSignedCertificate -Subject 'CN=SignetMail Graph (Docker)' -CertStoreLocation Cert:\CurrentUser\My `
        -KeyExportPolicy Exportable -KeySpec Signature -KeyAlgorithm RSA -KeyLength 2048 -NotAfter (Get-Date).AddYears(2)
    $secure = ConvertTo-SecureString $values['GRAPH_CERT_PASSWORD'] -AsPlainText -Force
    Export-PfxCertificate -Cert $cert -FilePath $graphPfx -Password $secure | Out-Null
    Export-Certificate -Cert $cert -FilePath $graphCer | Out-Null
    # Ključ naj živi samo v graph.pfx, ne tudi v shrambi Windows.
    Remove-Item -Path "Cert:\CurrentUser\My\$($cert.Thumbprint)"
    $newGraph = $true
}

# 3. .env
# LF brez BOM, da docker compose vrednosti (gesla) prebere brez odvečnih znakov.
$lines = $values.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }
[IO.File]::WriteAllText($envPath, (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding $false))

Write-Host ''
Write-Host 'Pripravljeno.' -ForegroundColor Green
if ($newGraph) {
    Write-Host "1. Entra -> SignetMail -> Certificates & secrets -> Certificates -> Upload: $graphCer"
}
Write-Host "2. Entra -> SignetMail -> Authentication -> Single-page application dodaj:"
Write-Host "     https://localhost:$Port/portal/"
Write-Host "     brk-multihub://localhost:$Port"
Write-Host '3. docker compose up -d --build'
Write-Host "4. https://localhost:$Port/health  in  https://localhost:$Port/portal/"
Write-Host "5. Add-in: prenesi https://localhost:$Port/addin/manifest.xml in ga v Outlooku dodaj kot datoteko."
