<#
.SYNOPSIS
  Nastavi SignetMail kot Windows storitev (kliče ga namestitveni program; lahko ga zaženete tudi ročno).
.EXAMPLE
  .\Configure-SignetMail.ps1 -InstallDir 'C:\Program Files\SignetMail' -HostName signetmail.firma.si `
      -EntraTenantId <guid> -EntraClientId <guid> -PortalOwner admin@firma.si -TlsPfx C:\certs\site.pfx -TlsPfxPassword '…'
.EXAMPLE
  .\Configure-SignetMail.ps1 -InstallDir 'C:\Program Files\SignetMail' -Uninstall
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $InstallDir,
  [string] $HostName,
  [string] $EntraTenantId,
  [string] $EntraClientId,
  [string] $PortalOwner,
  [string] $TlsPfx,
  [string] $TlsPfxPassword = '',
  [int] $Port = 443,
  [string] $DataDir = (Join-Path $env:ProgramData 'SignetMail'),
  [switch] $Uninstall
)
$ErrorActionPreference = 'Stop'
$serviceName = 'SignetMail'
$ruleName = 'SignetMail HTTPS'

function Stop-IfRunning {
  $svc = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
  if ($svc -and $svc.Status -ne 'Stopped') { Stop-Service -Name $serviceName -Force; $svc.WaitForStatus('Stopped', '00:00:30') }
}

if ($Uninstall) {
  Stop-IfRunning
  if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) { & sc.exe delete $serviceName | Out-Null }
  Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
  Write-Host "Storitev in pravilo požarnega zidu odstranjena. Podatki ostanejo v $DataDir."
  return
}

foreach ($name in 'HostName', 'EntraTenantId', 'EntraClientId', 'PortalOwner', 'TlsPfx') {
  if (-not (Get-Variable $name -ValueOnly)) { throw "Manjka parameter -$name." }
}
if (-not (Test-Path -LiteralPath $TlsPfx)) { throw "Datoteka s TLS certifikatom ne obstaja: $TlsPfx" }
$exe = Join-Path $InstallDir 'SignetMail.Api.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Ne najdem $exe." }

Stop-IfRunning
New-Item -ItemType Directory -Force -Path $DataDir, (Join-Path $DataDir 'data'), (Join-Path $DataDir 'certs') | Out-Null
$configPath = Join-Path $DataDir 'config.json'

# --- TLS certifikat v strojno shrambo ---
# Schannel pri strežniškem rokovanju potrebuje zasebni ključ v imeniku ključev. Nalaganje .pfx iz datoteke
# zato ne zadošča: pod navideznim računom brez profila pade, z efemernim ključem pa rokovanje ne uspe.
# Certifikat gre v LocalMachine\My, storitvenemu računu pa spodaj dodelimo pravico branja ključa.
$tlsCert = if ($TlsPfxPassword) {
  Import-PfxCertificate -FilePath $TlsPfx -CertStoreLocation 'Cert:\LocalMachine\My' `
    -Password (ConvertTo-SecureString $TlsPfxPassword -AsPlainText -Force)
} else {
  Import-PfxCertificate -FilePath $TlsPfx -CertStoreLocation 'Cert:\LocalMachine\My'
}
$tlsThumbprint = $tlsCert.Thumbprint
if (-not $tlsThumbprint) { throw "Certifikata iz $TlsPfx ni bilo mogoče uvoziti v LocalMachine\My." }

# --- Certifikat za branje imenika (Microsoft Graph): ustvari se enkrat, obstoječega ne prepišemo ---
$graphPfx = Join-Path $DataDir 'certs\graph.pfx'
$graphCer = Join-Path $DataDir 'certs\graph.cer'
$graphPassword = $null
if (Test-Path -LiteralPath $configPath) {
  $existing = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
  $graphPassword = $existing.SignetMail.Graph.CertificatePassword
}
if (-not (Test-Path -LiteralPath $graphPfx) -or -not $graphPassword) {
  $bytes = New-Object byte[] 24
  [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
  $graphPassword = [Convert]::ToBase64String($bytes)
  $cert = New-SelfSignedCertificate -Subject 'CN=SignetMail Graph' -KeyExportPolicy Exportable -KeySpec Signature `
    -KeyLength 2048 -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(2) -CertStoreLocation 'Cert:\CurrentUser\My'
  try {
    Export-PfxCertificate -Cert $cert -FilePath $graphPfx -Password (ConvertTo-SecureString $graphPassword -AsPlainText -Force) | Out-Null
    Export-Certificate -Cert $cert -FilePath $graphCer | Out-Null
  } finally { Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($cert.Thumbprint)" -ErrorAction SilentlyContinue }
}

# --- Nastavitve (zapis v JSON, ki ga aplikacija prebere ob zagonu) ---
$config = [ordered]@{
  AzureAd = @{ TenantId = $EntraTenantId; ClientId = $EntraClientId }
  SignetMail = [ordered]@{
    # TLS nastavi aplikacija sama (SignetMail:Tls), ne Kestrel iz nastavitev: storitev teče pod
    # navideznim računom brez profila, kjer Kestrelovo nalaganje .pfx pade z "Access denied".
    Tls = @{ CertificateThumbprint = $tlsThumbprint; Port = $Port }
    AcceptEula = $true   # pogoje je uporabnik sprejel v namestitvenem programu
    PublicUrl = $(if ($Port -eq 443) { "https://$HostName" } else { "https://${HostName}:$Port" })
    Portal = @{ TenantId = $EntraTenantId; ClientId = $EntraClientId; ApiScope = "api://$EntraClientId/access_as_user"; Owners = @($PortalOwner) }
    Directory = @{ Source = 'Graph' }
    Graph = @{ TenantId = $EntraTenantId; ClientId = $EntraClientId; CertificatePath = $graphPfx; CertificatePassword = $graphPassword }
    Database = @{ Provider = 'Sqlite'; ConnectionString = "Data Source=$(Join-Path $DataDir 'data\signetmail.db')" }
  }
}
$config | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $configPath -Encoding UTF8

# --- Pravice: mapa s podatki samo za storitev, skrbnike in SYSTEM (v njej so ključi in gesla) ---
& icacls.exe $DataDir /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null

# --- Storitev (virtualni račun brez posebnih pravic) in požarni zid ---
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) { & sc.exe delete $serviceName | Out-Null; Start-Sleep -Seconds 1 }
& sc.exe create $serviceName binPath= "`"$exe`"" start= delayed-auto obj= "NT SERVICE\$serviceName" DisplayName= 'SignetMail' | Out-Null
& sc.exe description $serviceName 'SignetMail: strežnik za e-poštne podpise' | Out-Null
& sc.exe failure $serviceName reset= 86400 actions= restart/5000/restart/30000/restart/60000 | Out-Null
& icacls.exe $DataDir /grant:r "NT SERVICE\${serviceName}:(OI)(CI)M" | Out-Null

# Storitveni račun mora brati zasebni ključ TLS certifikata; račun obstaja šele, ko je storitev ustvarjena.
$tlsKey = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($tlsCert)
$tlsKeyFile = if ($tlsKey -is [System.Security.Cryptography.RSACng]) {
  Join-Path $env:ProgramData "Microsoft\Crypto\Keys\$($tlsKey.Key.UniqueName)"
} else {
  Join-Path $env:ProgramData "Microsoft\Crypto\RSA\MachineKeys\$($tlsKey.CspKeyContainerInfo.UniqueKeyContainerName)"
}
if (Test-Path -LiteralPath $tlsKeyFile) {
  & icacls.exe $tlsKeyFile /grant "NT SERVICE\${serviceName}:(R)" | Out-Null
} else {
  Write-Warning "Datoteke z zasebnim ključem certifikata ni bilo mogoče najti ($tlsKeyFile); storitev ga morda ne bo mogla prebrati."
}

Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow | Out-Null

Start-Service -Name $serviceName
Write-Host ''
Write-Host 'SignetMail teče kot storitev.'
Write-Host "  Portal:        https://$HostName/portal/"
Write-Host "  Preverjanje:   https://$HostName/health"
Write-Host "  V Entra naloži certifikat: $graphCer (App registrations → SignetMail → Certificates & secrets)"
Write-Host '  Redirect URI (SPA), vsi trije:'
Write-Host "    https://$HostName/portal/"
Write-Host "    brk-multihub://$HostName"
Write-Host "    brk-9199bf20-a13f-4107-85dc-02114787ef48://$HostName"
Write-Host '    (zadnjega nova različica Entre zavrne; uporabite stari vmesnik ali Manifest)'

