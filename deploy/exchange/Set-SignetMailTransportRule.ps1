<#
.SYNOPSIS
    Ustvari ali posodobi transportno pravilo v Exchange Online, ki doda podpis sporočilom BREZ podpisa SignetMail.

.DESCRIPTION
    Varnostna mreža za sporočila, ki ne gredo skozi Outlook add-in — najpogosteje poslana z mobilnega
    telefona (Outlook za iOS/Android, vgrajena pošta). Add-in vsakemu sporočilu s podpisom doda glavo
    X-SignetMail; pravilo ima izjemo za to glavo, zato nobeno sporočilo ne dobi dveh podpisov.

    Pomembno:
      * Pravilo uporabljaj samo, ko je add-in uveden VSEM pošiljateljem v obsegu pravila (add-in deluje tudi
        v klasičnem Outlooku). Windows agent glave ne more dodati — njegovi uporabniki bi dobili dva podpisa,
        zato jih izključi s -SenderGroup ali pravila zanje ne uporabljaj.
      * Exchange podpis doda na DNO celotnega sporočila (tudi pod citiranim besedilom) in ga pošiljatelj
        med pisanjem ne vidi. Zato je to le rezerva, ne glavni kanal.
      * Žetoni %%DisplayName%% ipd. se napolnijo iz Entra ID/AD. Prazno polje pusti prazno vrstico —
        predloga je zato namenoma kratka.

    Pred zagonom: Connect-ExchangeOnline (modul ExchangeOnlineManagement), vloga Transport Rules ali Organization Management.

.PARAMETER Name
    Ime pravila.

.PARAMETER DisclaimerHtmlPath
    Datoteka s HTML podpisom z Exchange žetoni (%%DisplayName%%, %%Title%%, %%Company%%, %%Department%%,
    %%Phone%%, %%MobilePhone%%, %%WindowsEmailAddress%% …; celoten seznam je v $ExchangeTokens).
    Če ni podana, se uporabi vgrajena kratka predloga. Največ 5000 znakov.

.PARAMETER SenderGroup
    Neobvezno: pravilo velja samo za člane te skupine (npr. pilotna skupina ali uporabniki z add-inom).

.PARAMETER ExternalOnly
    Podpis dodaj samo sporočilom zunanjim prejemnikom.

.PARAMETER Mode
    Enforce (privzeto) ali Audit (pravilo samo beleži zadetke v sledenju sporočil — za preizkus).

.PARAMETER ShowParameters
    Ne kliče Exchangea; izpiše parametre, s katerimi bi bilo pravilo ustvarjeno (za pregled in teste).

.EXAMPLE
    Connect-ExchangeOnline
    .\Set-SignetMailTransportRule.ps1 -SenderGroup signetmail-pilot@primer.si -Mode Audit -WhatIf

.EXAMPLE
    .\Set-SignetMailTransportRule.ps1 -ShowParameters
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $Name = 'SignetMail - podpis za sporočila brez add-ina',
    [string] $DisclaimerHtmlPath,
    [string] $SenderGroup,
    [switch] $ExternalOnly,
    [ValidateSet('Enforce', 'Audit')]
    [string] $Mode = 'Enforce',
    [switch] $ShowParameters
)

$ErrorActionPreference = 'Stop'

# Enako ime kot SIGNATURE_HEADER v src/signetmail-addin/src/shared/signature.ts.
$SignatureHeader = 'X-SignetMail'
# Omejitev in žetoni za ApplyHtmlDisclaimerText po dokumentaciji New-TransportRule (Exchange Online).
$MaxDisclaimerLength = 5000
$ExchangeTokens = @(
    'City', 'Company', 'CountryOrRegion', 'Department', 'DisplayName', 'Fax', 'FirstName', 'HomePhone',
    'Initials', 'LastName', 'Manager', 'MobilePhone', 'Notes', 'Office', 'Pager', 'Phone', 'PostalCode',
    'PostOfficeBox', 'StateOrProvince', 'StreetAddress', 'Title', 'UserPrincipalName', 'WindowsEmailAddress'
)

$DefaultDisclaimerHtml = @'
<table cellpadding="0" cellspacing="0" border="0" style="border-collapse:collapse;font-family:Arial,Helvetica,sans-serif;font-size:12px;line-height:17px;color:#1f2937;margin-top:12px;">
  <tr><td style="padding:0 0 0 10px;border-left:3px solid #0f766e;">
    <b style="font-size:13px;color:#111827;">%%DisplayName%%</b><br>
    <span style="color:#4b5563;">%%Title%%</span><br>
    <span style="color:#0f766e;font-weight:bold;">%%Company%%</span><br>
    <span>%%Phone%%</span>
  </td></tr>
</table>
'@

function Get-DisclaimerHtml {
    if (-not $DisclaimerHtmlPath) {
        return $DefaultDisclaimerHtml.Trim()
    }

    if (-not (Test-Path -LiteralPath $DisclaimerHtmlPath)) {
        throw "Datoteka s podpisom ne obstaja: $DisclaimerHtmlPath"
    }

    return (Get-Content -LiteralPath $DisclaimerHtmlPath -Raw -Encoding UTF8).Trim()
}

$html = Get-DisclaimerHtml
if ($html.Length -gt $MaxDisclaimerLength) {
    throw "HTML podpisa ima $($html.Length) znakov; Exchange dovoli največ $MaxDisclaimerLength. Skrajšaj ga ali odstrani vgrajene sloge."
}

$unknownTokens = [regex]::Matches($html, '%%([A-Za-z]+)%%') |
    ForEach-Object { $_.Groups[1].Value } |
    Where-Object { $_ -notin $ExchangeTokens } |
    Sort-Object -Unique
if ($unknownTokens) {
    throw "Neznani Exchange žetoni: $(($unknownTokens | ForEach-Object { "%%$_%%" }) -join ', '). Dovoljeni: $(($ExchangeTokens | ForEach-Object { "%%$_%%" }) -join ', ')"
}

if ($html -notmatch '%%DisplayName%%') {
    Write-Warning 'HTML ne vsebuje %%DisplayName%% — vsi pošiljatelji bodo imeli enak podpis.'
}

$ruleParameters = [ordered]@{
    Name                               = $Name
    Mode                               = $Mode
    FromScope                          = 'InOrganization'
    ApplyHtmlDisclaimerLocation        = 'Append'
    ApplyHtmlDisclaimerText            = $html
    # Če podpisa ni mogoče vstaviti (podpisano/šifrirano sporočilo), ga dostavi brez podpisa.
    # Privzeti Wrap bi sporočilo zavil kot prilogo v novo sporočilo, kar je za podpis slabše.
    ApplyHtmlDisclaimerFallbackAction  = 'Ignore'
    # Izjema: sporočila, ki jim je add-in že vstavil podpis ("." = glava obstaja z vsaj enim znakom).
    ExceptIfHeaderMatchesMessageHeader = $SignatureHeader
    ExceptIfHeaderMatchesPatterns      = @('.')
    Comments                           = "SignetMail: rezervni podpis za sporočila brez glave $SignatureHeader (npr. s telefona)."
}

if ($ExternalOnly) {
    $ruleParameters.SentToScope = 'NotInOrganization'
}

if ($SenderGroup) {
    $ruleParameters.FromMemberOf = @($SenderGroup)
}

if ($ShowParameters) {
    return [pscustomobject]$ruleParameters
}

foreach ($cmdlet in 'Get-TransportRule', 'New-TransportRule', 'Set-TransportRule') {
    if (-not (Get-Command $cmdlet -ErrorAction SilentlyContinue)) {
        throw "Ukaz $cmdlet ni na voljo. Najprej: Install-Module ExchangeOnlineManagement; Connect-ExchangeOnline"
    }
}

$existing = Get-TransportRule -Identity $Name -ErrorAction SilentlyContinue
if ($existing) {
    $update = [ordered]@{} + $ruleParameters
    $update.Remove('Name')
    if ($PSCmdlet.ShouldProcess($Name, 'Posodobi transportno pravilo')) {
        Set-TransportRule -Identity $Name @update
        Write-Host "Pravilo '$Name' posodobljeno (način: $Mode)."
    }
}
elseif ($PSCmdlet.ShouldProcess($Name, 'Ustvari transportno pravilo')) {
    New-TransportRule @ruleParameters | Out-Null
    Write-Host "Pravilo '$Name' ustvarjeno (način: $Mode)."
}
