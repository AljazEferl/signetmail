# SignetMail

Centralno upravljanje e-poštnih podpisov za Microsoft 365 in on-prem Exchange.
Podatki pridejo iz Entra ID / AD, podpis se ustvari iz predloge in dostavi v Outlook
prek treh kanalov: Outlook add-in, Windows agent in (kasneje) transportno pravilo.

## Licenca

SignetMail je **odprta koda pod [AGPL-3.0](LICENSE)**: uporaba v lastnem podjetju je brezplačna in brez omejitev — koliko zaposlenih imaš, ni pomembno in ni nobenega plačljivega nivoja. Če program spremeniš in ga prek omrežja ponudiš ljudem zunaj svoje organizacije, moraš svoje spremembe objaviti pod isto licenco.

Za tiste, ki AGPL ne morejo sprejeti — ponudniki gostovanja, IT-partnerji, zaprti izdelki, podjetja s politiko proti copyleftu — je na voljo [komercialna licenca](LICENSE-COMMERCIAL.md) (info@signetmail.si).

Avtorske pravice, ime in logotip: [COPYRIGHT.md](COPYRIGHT.md) in [TRADEMARK.md](TRADEMARK.md). Prispevki: [CONTRIBUTING.md](CONTRIBUTING.md). Podpora: [SUPPORT.md](SUPPORT.md). Varnost: [SECURITY.md](SECURITY.md).

**Gostovanje** na `app.signetmail.si` je plačljiva storitev avtorja — plača se strežnik in njegovo delo, ne program. Sam ga lahko gostiš brezplačno.

Če ti je projekt koristen, ga lahko podpreš z donacijo (povezava na spletni strani projekta).

## Dokumentacija

Celotna dokumentacija v angleščini (namestitev, Entra, portal, pravila, kampanje, varnost, operacije, odpravljanje težav) je v `docs/content/*.md`. Ob gradnji Docker slike se pretvori v statične strani, ki jih strežnik ponuja na `https://<strežnik>/docs/`. Lokalno: `cd docs && npm ci && npm run build` (izpis v `src/SignetMail.Api/wwwroot/docs`); gradnja preveri tudi vse povezave in sidra.

## Struktura

```
signetmail/
  src/
    SignetMail.Core/            modeli, Liquid renderer, pravila za izbiro predloge (deli ga API in agent)
    SignetMail.Api/             ASP.NET Core API: sinhronizacija imenika, /api/v1/signature, /health
      templates/default/        predloga podpisa (Liquid)
      sample-users.json         testni uporabniki za lokalni razvoj
    SignetMail.Agent/           Windows agent za klasični Outlook
    signetmail-addin/           Outlook add-in (TypeScript) za novi Outlook, splet in Mac
    signetmail-portal/          upravljavski portal (React + Fluent UI), streže ga API pod /portal/
  tests/
    SignetMail.Core.Tests/      testi rendererja in predlog
    SignetMail.Agent.Tests/     testi agenta (formati, zapis datotek, sinhronizacija)
    SignetMail.Api.Tests/       integracijski testi API-ja in portala (pravice, delovni tok, verzije)
  deploy/agent/                 install.ps1 / uninstall.ps1 (Scheduled Task)
  deploy/exchange/              transportno pravilo za sporočila brez add-ina
  deploy/docker/                Dockerfile in docker-compose za strežnik v domeni (Kerberos)
  deploy/cloud/                 docker-compose s Caddyjem za javni strežnik (Let's Encrypt)
  deploy/local/                 docker-compose za Docker Desktop na svojem računalniku (localhost:8443)
  .github/workflows/            CI: build, testi, objava agenta kot artefakt
```

## Lokalni zagon

Potrebuješ .NET SDK 10.

```bash
dotnet restore
dotnet test
dotnet run --project src/SignetMail.Api
```

V okolju Development API uporablja `sample-users.json` in ne rabi tenanta. Odpri:

- `https://localhost:7180/dev/preview?upn=ana.novak@primer.si` — predogled polnega podpisa
- `https://localhost:7180/dev/preview?upn=ana.novak@primer.si&kind=reply` — kratek podpis
- `https://localhost:7180/health` — stanje sinhronizacije

Klic API-ja, kot ga bosta delala add-in in agent (prijava z razvojno glavo):

```bash
curl -k -H "X-SignetMail-Dev-User: marko.kranjc@primer.si" "https://localhost:7180/api/v1/signature?kind=new"
```

Odgovor:

```json
{ "templateId": "default", "kind": "New", "html": "<table …", "text": "Marko Kranjc…", "hash": "3f1c…" }
```

`hash` se spremeni samo, ko se spremeni vsebina — agent po njem ve, ali mora prepisati datoteke.

## Avtentikacija

Endpoint `/api/v1/*` sprejme tri načine prijave, izbere se samodejno:

| Glava | Shema | Kdo |
|---|---|---|
| `Authorization: Bearer …` | Entra ID (Microsoft.Identity.Web) | Outlook add-in, admin portal |
| brez (izziv `Negotiate`) | Kerberos | Windows agent v domeni |
| `X-SignetMail-Dev-User: upn` | razvojna | samo `Development` + `EnableDevelopmentAuth` |

Uporabnik se v imeniku poišče po `oid` → UPN → `DOMENA\sAMAccountName`.

## Povezava z Entra ID (produkcija)

1. **App registration** "SignetMail API" v Entra ID.
2. **API permissions → Application → Microsoft Graph → `User.Read.All`**, nato *Grant admin consent*. Za dodelitev podpisov **skupinam** dodaj še `Group.Read.All` in `GroupMember.Read.All` (brez njiju portal pokaže opozorilo in dodelitev po skupinah ne deluje; osebe in atributi delujejo naprej).
3. **Certificates & secrets → Certificates**: naloži javni del certifikata (brez client secreta).
4. V `appsettings.json` (ali okoljske spremenljivke `SignetMail__Graph__…`):

```json
"SignetMail": {
  "Directory": { "Source": "Graph" },
  "Graph": {
    "TenantId": "<tenant-id>",
    "ClientId": "<client-id>",
    "CertificatePath": "/etc/signetmail/signetmail-graph.pfx",
    "CertificatePassword": "<iz user-secrets ali okolja>"
  }
}
```

Na Windows strežniku lahko namesto datoteke uporabiš `CertificateThumbprint` (shramba `My`).
Gesel in odtisov ne commitaj — za lokalni razvoj uporabi `dotnet user-secrets`.

## Portal

Spletni portal za upravljanje podpisov na `https://<api>/portal/`.

- **Organizacije v drevesu** (npr. Skupina Acme → Acme, TEX …). Podatki (`org.*` v predlogah: ime, naslov,
  logo, barva, poljubna polja) se dedujejo: podrejena organizacija nastavi samo, kar se razlikuje.
- **Podpisi z verzijami.** Urejanje spreminja samo osnutek; uporabniki vedno dobijo **objavljeno** verzijo.
  Urednik pošlje osnutek v pregled, admin ga objavi s komentarjem. Vsaka objava je nespremenljiva verzija,
  ki jo lahko pogledaš in povrneš. Izklopljen podpis se preskoči in velja naslednje pravilo.
- **Predogled v živo** med tipkanjem, za katerokoli osebo iz imenika in katerokoli organizacijo.
- **Pravila**: kdo (podjetje, oddelek, konec e-pošte) dobi kateri podpis s podatki katere organizacije.
  Stran *Kdo dobi kateri podpis* pokaže rezultat za izbrano osebo, preden kaj spremeniš.
- **Dostopi na treh ravneh**: celoten sistem, organizacija (velja tudi za vse pod njo) ali posamezen podpis.

| Vloga | Sme |
|---|---|
| Bralec | ogled podpisov, pravil, kampanj in statistike, predogledi |
| Urednik | urejanje osnutkov, pošiljanje v pregled, povrnitev verzije v osnutek, **priprava kampanj** (potrdi jih Admin) |
| Admin | objava, izklop, brisanje, pravila, **potrjevanje kampanj**, podatki organizacije, podrejene organizacije, dostopi (do Admin) |
| Lastnik | vse, tudi organizacije na najvišji ravni in globalni dostopi (samo globalna vloga) |

Učinkovita vloga je največja izmed globalne vloge, vloge na organizaciji ali kateri koli nadrejeni in (za podpis) vloge na podpisu.
Razpredelnica pravic je v portalu na strani *Dostopi*.

**Priporočena razdelitev:** majhna skupina Adminov (ali Lastnikov) na vrhu drevesa za objavo in pravila; urejevalci
(npr. marketing, komunikacije) dobijo vlogo Urednik na *svoji organizaciji* (velja tudi za vse pod njo) ali samo na
*posameznih podpisih*; vsi ostali, ki morajo kaj videti, Bralec. Urednik ničesar ne spusti med uporabnike sam:
podpis objavi Admin po pregledu, Urednikovo kampanjo pa potrdi Admin (vsaka Urednikova sprememba potrditev razveljavi).

**Vloge za skupine (Entra):** vlogo lahko dodeliš tudi varnostni skupini namesto vsakemu posebej. V *Dostopi* vnesi
object ID skupine (Entra → Groups → Object Id); vsi člani skupine dobijo vlogo. Za to mora žeton vsebovati skupine:
v registraciji aplikacije *Token configuration → Add groups claim → Security groups* (za *Access* žeton), po možnosti
*Groups assigned to the application*, da jih ni preveč. Če ima oseba preveč skupin, Entra seznam izpusti (preseganje
omejitve ~200); portal to pokaže z opozorilom in takrat velja le vloga, dodeljena osebi neposredno.

- **Revizijska sled**: vsaka sprememba (kdo, kdaj, kaj) za lastnika in admine organizacij.

Podatki so v bazi (privzeto SQLite `src/SignetMail.Api/data/signetmail.db`, za produkcijo tudi PostgreSQL:
`SignetMail:Database:Provider = Postgres`). Ob prvem zagonu se prazna baza napolni iz mape `templates/` in
nastavitev `Organization`, `Organizations`, `Rules`; kasneje se te nastavitve ne uporabljajo več.
Lastniki iz `SignetMail:Portal:Owners` dobijo vlogo Lastnik ob vsakem zagonu (tako se v nov sistem sploh prijaviš).
Nova namestitev (Production) se začne z eno organizacijo **Moje podjetje**, ki jo v portalu preimenuješ in izpolniš
(*Organizacije*); vzorčni organizaciji »Primer« in pravila so samo v `appsettings.Development.json`.

**Logotip:** pri organizaciji klikni *Naloži sliko* (PNG, JPEG ali GIF do 1 MB; SVG ni podprt, ker ga poštni odjemalci
ne prikažejo), nato *Shrani*. Slika se shrani v `data/uploads/` (`SignetMail:Portal:UploadsPath`, v Dockerju znotraj
volumna) in je javno na `https://<strežnik>/uploads/<hash>.png`, ker jo prejemnik pošte naloži neposredno — zato mora
biti strežnik dosegljiv z interneta (na `localhost` logotipa prejemniki ne vidijo). Slike se ob brisanju organizacije
ne brišejo; ime je vsebinski hash, zato se enaka slika ne podvaja.

### Lokalno

```powershell
cd src\signetmail-portal
npm install
npm run build              # zgradi v src\SignetMail.Api\wwwroot\portal
cd ..\..
dotnet run --project src\SignetMail.Api --launch-profile SignetMail.Api
```

Odpri `https://localhost:7180/portal/` in se prijavi kot `ana.novak@primer.si` (lastnik v `appsettings.Development.json`;
razvojna prijava brez gesla deluje samo v okolju Development). Za razvoj z vročim osveževanjem: `npm run dev`
(`http://localhost:5173/portal/`, klici gredo prek proxyja na API).

### Prijava z Entra ID

Ena registracija aplikacije zadošča za portal in API:

1. **Entra ID → App registrations → New registration**: ime `SignetMail`, *Accounts in this organizational directory only*.
2. **Authentication → Add a platform → Single-page application**: redirect URI `https://<api>/portal/`.
3. **Expose an API**: Application ID URI `api://<client-id>`, scope `access_as_user`
   (*Admins and users*, npr. "Dostop do SignetMail").
4. **API permissions → Add → My APIs → SignetMail → access_as_user**, nato *Grant admin consent*.
5. **Manifest**: `"requestedAccessTokenVersion": 2` (v2 žetoni vsebujejo `preferred_username`).
6. Nastavitve API-ja:

```json
"AzureAd": {
  "Instance": "https://login.microsoftonline.com/",
  "TenantId": "<tenant-id>",
  "ClientId": "<client-id>"
},
"SignetMail": {
  "Portal": {
    "Owners": [ "tvoje.ime@podjetje.si" ],
    "ClientId": "<client-id>",
    "TenantId": "<tenant-id>",
    "ApiScope": "api://<client-id>/access_as_user"
  }
}
```

Portal te nastavitve prebere iz `/portal/config.json`, zato je isti build uporaben v vseh okoljih.
Vloge se ne upravljajo v Entra ID, ampak v portalu (*Dostopi*), vezane na UPN ali Entra object id.

## Kampanje in zasebnost (GDPR)

Kampanja je pasica (slika s povezavo), ki se doda na konec podpisa izbranih ljudi za izbrano obdobje. Nastavi se v portalu pod **Kampanje**; občinstvo je določeno z enakimi kriteriji kot pri pravilih (podjetje, oddelek, konec e-pošte), uporabnik pa dobi največ eno pasico (zmaga manjša prioriteta). Ob začetku in koncu kampanje se podpis sam posodobi (pasica je del odtisa podpisa). Slika mora imeti naslov https (http samo za localhost), naloži se lahko tudi v portalu.

**Kaj se meri**

| Številka | Kako nastane |
|---|---|
| Vstavljeno | Kolikokrat je API vrnil podpis s to pasico za novo sporočilo (add-in, agent). Točna številka, odraža pošiljateljevo stran. |
| Kliki | Pasica kaže na `/c/<id>`: strežnik prešteje klik in preusmeri na cilj z `utm_source=email-signature`, `utm_medium=email`, `utm_campaign=<oznaka>`. Že nastavljene `utm_*` vrednosti ostanejo. Kliki ljudi so ločeni od varnostnih pregledovalnikov povezav, predogledov in robotov (po User-Agentu in metodi), zato so rahlo konservativni. |
| Delež klikov | kliki / vstavljeno |

Preusmeritev deluje tudi po koncu kampanje in šteje naprej, ker stari maili ostanejo v nabiralnikih; po izbrisu kampanje povezava preneha delovati. Statistika je v portalu (graf zadnjih 30 dni) in kot CSV (`/api/portal/campaigns/<id>/stats.csv`). Kampanje ureja Admin organizacije, statistiko vidi vsak z vlogo (Viewer in več) v organizaciji.

**Odprtij ne merimo** (namenoma): sledilna pikslica je nezanesljiva (Apple Mail jo sproži za vse, Outlook slike privzeto blokira, Gmail jih predpomni) in zahteva obdelavo podatkov o prejemnikih.

**Zasebnost po zasnovi**

- Baza hrani samo dnevne seštevke po kampanji (`CampaignStats`: kampanja, dan UTC, vstavljeno, kliki). Nobenega IP naslova, User-Agenta, piškotka, imena ali e-poštnega naslova prejemnika.
- Preusmeritev ne postavlja piškotkov, pošlje `Referrer-Policy: no-referrer` in `Cache-Control: no-store`; User-Agent se prebere samo v pomnilniku za ločevanje robotov. Ciljni naslov je shranjen pri kampanji, ne v zahtevi, zato ni odprte preusmeritve.
- Ker ni sledenja posameznikom in nič ni shranjeno na prejemnikovi napravi, običajno ne gre za obdelavo osebnih podatkov prejemnikov in privolitev ni potrebna. To je tehnična zasnova, ne pravno mnenje: pravno oceno (in morebitni zapis v evidenci obdelav ter obvestilo na ciljni strani) prepustite pooblaščencu za varstvo podatkov. Ciljna stran marketinga ima lastna pravila (analitika, piškotki) neodvisno od SignetMaila.
- Za pošiljatelje (zaposlene) se beleži samo skupno število vstavitev kampanje, ne po osebi. Ustvarjanje, urejanje in brisanje kampanj je v revizijski sledi.

## Predloge

Vsaka predloga je mapa v `src/SignetMail.Api/templates/`:

| Datoteka | |
|---|---|
| `new.html.liquid` | obvezno — polni podpis |
| `new.txt.liquid` | obvezno — tekstovna verzija |
| `reply.html.liquid` | neobvezno — kratek podpis za odgovor |
| `reply.txt.liquid` | neobvezno |

Od uvedbe portala se predloge urejajo v portalu; mapa `templates/` služi samo za začetno polnjenje prazne baze.

Na voljo so `user.*` (`displayName`, `jobTitle`, `department`, `companyName`, `officeLocation`,
`mail`, `mobilePhone`, `businessPhone`, `ext.ext1`…`ext.ext15`) in `org.*` (iz `SignetMail:Organization`).
Vse vrednosti se v HTML samodejno kodirajo. Prazna polja so `nil`, zato `{% if user.mobilePhone %}`
skrije vrstico, če telefona ni.

HTML za Outlook: samo tabele, ves CSS inline, slike z absolutnim `https://` URL-jem in `width`/`height`.

Katero predlogo dobi kdo, določajo `SignetMail:Rules` (prvo ujemanje zmaga):

```json
"Rules": [
  { "TemplateId": "finance", "Department": "Finance" },
  { "TemplateId": "group", "UpnSuffix": "@skupina-primer.si" },
  { "TemplateId": "default" }
]
```

## Windows agent

Agent za **klasični Outlook** na računalnikih v domeni. Ob vsakem zagonu:

1. pokliče `GET /api/v1/signature?kind=new` in `?kind=reply` kot prijavljeni uporabnik (Kerberos, brez gesel)
2. če se `hash` spremeni ali datoteke manjkajo, zapiše v `%APPDATA%\Microsoft\Signatures`:
   `SignetMail.htm` (UTF-8), `SignetMail.txt` (UTF-16) in `SignetMail.rtf`, enako za `SignetMail Reply`
3. v `HKCU\Software\Microsoft\Office\16.0\Common\MailSettings` nastavi `NewSignature` in `ReplySignature`
4. v `HKCU\Software\Microsoft\Office\16.0\Outlook\Setup` nastavi `DisableRoamingSignaturesTemporaryToggle = 1`,
   da Outlook podpisov ne prepiše iz oblaka

Vse je v HKCU in profilu uporabnika, zato agent ne rabi admin pravic.
Dnevnik in stanje: `%LOCALAPPDATA%\SignetMail\agent.log`, `state.json`.

### Objava in namestitev

```bash
dotnet publish src/SignetMail.Agent -c Release -r win-x64 -o artifacts/agent
```

Dobiš en sam `SignetMail.Agent.exe` (brez odvisnosti od nameščenega .NET). CI ga ob vsakem pushu objavi
kot artefakt `signetmail-agent-win-x64` skupaj s skriptama. Namestitev (kot admin):

```powershell
.\install.ps1 -ApiUrl https://signetmail.example.local/
```

Skripta skopira agenta v `C:\Program Files\SignetMail\Agent` in ustvari task `\SignetMail\SignetMail Agent`,
ki za vsakega uporabnika teče ob prijavi in nato vsake 4 ure. Za Intune: Win32 app z ukazom
`powershell -ExecutionPolicy Bypass -File install.ps1 -ApiUrl …`, odstranitev z `uninstall.ps1`.

Ročni preizkus na svojem računalniku:

```cmd
SignetMail.Agent.exe --api-url https://signetmail.example.local/ --dry-run
type %LOCALAPPDATA%\SignetMail\agent.log
```

Argumenti: `--config pot`, `--api-url url`, `--force` (zapiši ne glede na hash), `--dry-run` (nič ne spremeni).

### Kerberos na strani API-ja

Da Windows odjemalec dobi Kerberos vstopnico za API, mora imeti servisni račun, pod katerim teče API,
registriran SPN za ime, ki ga agent kliče:

```cmd
setspn -S HTTP/signetmail.example.local CORP\svc-signetmail
```

Na Linuxu API potrebuje še keytab za ta SPN (`KRB5_KTNAME`). Brez SPN Windows pade na NTLM ali pa prijava ne uspe.

## Outlook add-in

Add-in za **novi Outlook za Windows, Outlook na spletu in Mac**, kjer agent ne deluje.

- **Samodejno:** ob novem mailu, odgovoru ali posredovanju Outlook zažene `onNewMessageComposeHandler`,
  ki pridobi podpis z API-ja in ga vstavi z `setSignatureAsync` (nov mail = polni, odgovor = kratek podpis)
- **Ročno:** gumb *Podpis* v traku med pisanjem odpre podokno s predogledom in gumboma za vstavljanje
- **Brez povezave:** zadnji podpis se shrani v `roamingSettings`; če API ni dosegljiv, se vstavi shranjeni
- **Glava `X-SignetMail`:** označi sporočilo s podpisom, da ga transportno pravilo ne podpiše še enkrat
- uporabnikov ročni Outlook podpis se izklopi (`disableClientSignatureAsync`), da nista dva

**Prijava:** add-in se v API prijavi z **Nested App Auth** (MSAL v Outlooku): uporabi račun, s katerim je
uporabnik že prijavljen v Outlook, brez dodatnega okna. Samodejni zagon ob novem mailu poskusi samo tiho;
podokno lahko odpre okno za prijavo. Klasični Outlook (JS-only runtime) NAA ne podpira — tam podpis vstavlja
Windows agent. Brez prijave (lokalno) se uporabi razvojna glava z e-pošto iz Outlooka.

Add-in ob zagonu prebere `config.json` poleg svojih strani (naslov API-ja, prijava). Na strežniku ga
sestavi API iz istih nastavitev kot portal, zato ista zgradba deluje na vsakem naslovu.

### Namestitev v tenant (gostovano na API-ju)

1. V registraciji aplikacije **Authentication → Single-page application** dodaj redirect URI
   `brk-multihub://<ime strežnika>` (npr. `brk-multihub://app.signetmail.si`). To je pogoj za NAA.
2. **Microsoft 365 admin center → Settings → Integrated apps → Upload custom apps → Office Add-in →
   Provide link to the manifest file:** `https://<ime strežnika>/addin/manifest.xml`, dodeli uporabnikom ali skupini.
   Prikaz v Outlooku lahko traja do nekaj ur (za hiter preizkus: *Get Add-ins → My add-ins → Add from URL*).

### Lokalni preizkus z osebnim @outlook.com računom

Potrebuješ Node.js 22 in API, ki teče lokalno.

1. **Dodaj se v `src/SignetMail.Api/sample-users.json`** z `userPrincipalName` = tvoj @outlook.com naslov
   (samo lokalno, ne commitaj), nato zaženi API:
   ```powershell
   dotnet run --project src\SignetMail.Api --launch-profile SignetMail.Api
   ```
   Certifikat API-ja mora biti zaupanja vreden: `dotnet dev-certs https --trust`.

2. **Zgradi in zaženi add-in** (drug terminal):
   ```powershell
   cd src\signetmail-addin
   npm install
   npm start
   ```
   Ob prvem zagonu te Windows vpraša, ali zaupaš razvojnemu certifikatu za `localhost` — potrdi.
   Preveri, da se `https://localhost:3000/taskpane.html` odpre v brskalniku brez opozorila.

3. **Naloži add-in (sideload)** v Outlook na spletu (`outlook.live.com`) ali novi Outlook z @outlook.com računom:
   *Aplikacije / Get Add-ins → My add-ins → Custom add-ins → Add a custom add-in → Add from file* →
   `src\signetmail-addin\dist\manifest.xml`.

4. **Nov mail → gumb Podpis** v traku → *Vstavi podpis*. Podokno pokaže predogled in hash.
   Samodejno vstavljanje ob novem mailu je odvisno od odjemalca in vrste računa; gumb deluje povsod.

Gmail računi v novem Outlooku add-inov ne podpirajo.

### Build za drug naslov

```powershell
$env:SIGNETMAIL_ADDIN_URL="https://addin.primer.si"; $env:SIGNETMAIL_API_URL="https://signetmail.primer.si/"; npm run build
```

`dist/manifest.xml` ima potem vse URL-je nastavljene na ta naslov. CI ob vsakem pushu add-in preveri
(typecheck, testi, Microsoftova validacija manifesta) in objavi `dist/` kot artefakt `signetmail-addin-dev`.

## Podpis za sporočila s telefona (transportno pravilo)

Outlook za iOS/Android in vgrajene poštne aplikacije add-inov ne zaženejo. Za taka sporočila lahko
Exchange Online podpis doda na strežniku:

- add-in vsakemu sporočilu, ki mu vstavi podpis, doda glavo `X-SignetMail: new; <hash>`
- pravilo `deploy/exchange/Set-SignetMailTransportRule.ps1` doda podpis samo sporočilom **brez** te glave,
  zato nobeno sporočilo nima dveh podpisov

```powershell
Connect-ExchangeOnline
# najprej v načinu Audit (samo beleži v sledenju sporočil) in samo za pilotno skupino
.\deploy\exchange\Set-SignetMailTransportRule.ps1 -SenderGroup signetmail-pilot@primer.si -Mode Audit -WhatIf
.\deploy\exchange\Set-SignetMailTransportRule.ps1 -SenderGroup signetmail-pilot@primer.si -Mode Audit
```

Omejitve, ki jih določa Exchange:
- podpis pride na **dno celotnega sporočila** (tudi pod citirano besedilo) in ga pošiljatelj ne vidi
- žetoni (`%%DisplayName%%`, `%%Title%%`, `%%Phone%%`, `%%MobilePhone%%` …) prazno polje pustijo prazno;
  skripta zavrne neznane žetone in HTML nad 5000 znakov
- podpisana/šifrirana sporočila ostanejo brez podpisa (`ApplyHtmlDisclaimerFallbackAction Ignore`)
- **uporabnikov Windows agenta ne vključi** — agent glave ne more dodati, zato bi dobili dva podpisa.
  Pravilo omeji z `-SenderGroup` na uporabnike, ki imajo add-in (ta deluje tudi v klasičnem Outlooku).

## Docker

API je na voljo kot Docker image (Linux, neprivilegiran uporabnik, GSSAPI za Kerberos):

```bash
docker build -f deploy/docker/Dockerfile -t signetmail-api .
docker run --rm -p 8080:8080 signetmail-api      # vzorčni uporabniki, http://localhost:8080/health
```

CI ob vsakem PR-ju image zgradi in zažene dimni preizkus (HTTP in HTTPS s priklopljenim certifikatom,
`/health`, 401 z izzivom Negotiate, izklopljeni razvojni endpointi, statični logo, ne teče kot root).
Po združitvi v `main` ga objavi v GitHub Container Registry kot
`ghcr.io/aljazeferl/signetmail-api:latest` in `:sha-<commit>`.

Image vsebuje tudi portal (`/portal/`); baza je v `/app/data` (volume).

Produkcijska postavitev: `deploy/docker/docker-compose.yml` (TLS neposredno v Kestrelu, Entra ID/Graph,
Kerberos keytab, lastna konfiguracija in predloge prek priklopljenih datotek) in `.env.example`.
Image je javen (`ghcr.io/aljazeferl/signetmail-api`), prijava ni potrebna. Za produkcijo lahko
različico pripneš (`SIGNETMAIL_VERSION=1.0.0`).

## Docker na svojem računalniku (s pravim tenantom)

`deploy/local/`: API, portal in add-in v Dockerju na `https://localhost:8443` z zaupanja vrednim razvojnim
certifikatom. Image se zgradi iz kopije repozitorija, brez GHCR. Za preizkus v Outlooku na istem računalniku
(Outlook na spletu ali novi Outlook); logotipov s `localhost` prejemniki ne vidijo.

```powershell
cd deploy\local
.\setup.ps1 -TenantId <tenant-id> -ClientId <client-id> -Owner <tvoj UPN>
docker compose up -d --build
```

Skripta ustvari `certs\https.pfx` (localhost), `certs\graph.pfx` + `graph.cer` (Graph) in `.env`, nato izpiše,
kaj dodati v Entra: `graph.cer` pod *Certificates*, pod *Single-page application* pa
`https://localhost:8443/portal/` in `brk-multihub://localhost:8443`.
Add-in: prenesi `https://localhost:8443/addin/manifest.xml` in ga v Outlooku dodaj kot datoteko
(*Add from URL* ne deluje, ker Microsoft `localhost` ne doseže). Posodobitev: `git pull`, nato
`docker compose up -d --build`; baza ostane v volumnu `signetmail-data`.

## Objava v oblaku (npr. Hetzner)

`deploy/cloud/`: Caddy s samodejnim certifikatom Let's Encrypt pred API-jem. Streže API, portal (`/portal/`)
in Outlook add-in (`/addin/`) na enem naslovu. Brez Kerberosa (za Windows agenta v domeni glej `deploy/docker`).

1. **DNS:** zapis `A` (in `AAAA`) `app.<domena>` → IP strežnika. Vrata 80 in 443 odprta.
2. **Na strežniku** (Docker z vtičnikom compose):
   ```bash
   mkdir -p ~/signetmail && cd ~/signetmail
   # iz repozitorija: deploy/cloud/docker-compose.yml, Caddyfile, .env.example, setup.sh
   cp .env.example .env && nano .env        # SIGNETMAIL_HOST, ENTRA_*, PORTAL_OWNER, GRAPH_CERT_PASSWORD
   ./setup.sh                               # data/ in certs/graph.pfx + graph.cer
   docker compose up -d
   ```
3. **Entra ID** (registracija SignetMail):
   - *Certificates & secrets → Upload* `certs/graph.cer` (branje imenika prek Graph, `User.Read.All`; za skupine še `Group.Read.All` + `GroupMember.Read.All`)
   - *Authentication → Single-page application*: `https://<ime>/portal/` in `brk-multihub://<ime>`
4. Preveri `https://<ime>/health` (število uporabnikov iz tenanta), prijavo v `https://<ime>/portal/`
   in add-in iz `https://<ime>/addin/manifest.xml`.

Posodobitev: `docker compose pull && docker compose up -d`. Baza je v `data/` — to mapo varnostno kopiraj.

## Načrt

- [x] Jedro: renderer, pravila, sinhronizacija iz Graph, `/signature`, `/health`
- [x] Windows agent (`SignetMail.Agent`): zapis v `%APPDATA%\Microsoft\Signatures`, register, Scheduled Task
- [x] Outlook add-in (`signetmail-addin`): `OnNewMessageCompose` + `setSignatureAsync`, podokno, predpomnilnik
- [x] Prijava add-ina z Entra ID (NAA) namesto razvojne glave
- [x] Objava v oblaku: Caddy + Let's Encrypt, add-in gostovan na API-ju (`/addin/manifest.xml`)
- [x] Portal: organizacije z dedovanjem, podpisi z verzijami in potrjevanjem, pravila, vloge, revizija (SQLite/PostgreSQL)
- [ ] Migracije sheme baze (zdaj EnsureCreated — ob spremembi modela je potrebna nova baza)
- [ ] Vloge prek Entra skupin (zdaj posamezni UPN/object id)
- [x] Nalaganje logotipov v portal (`/uploads/`) namesto zunanjih URL-jev
- [x] Transportno pravilo z izjemo `X-SignetMail` za mobilne naprave
- [ ] Slike v podpisih kot lokalne datoteke (`Ime_files`) za agenta
- [x] Docker image + Kerberos keytab za Linux gostovanje

## Stanje, časovnica in načrt

**Stanje (oktober 2026):** produkt je v **aktivnem razvoju** in se pripravlja na javno izdajo kot brezplačen program za manjša podjetja (brez objave izvorne kode; javni sta le namestitev in dokumentacija). Produkcijska namestitev teče pri enem naročniku (en tenant). Namestitev z Dockerjem je pripravljena, Windows namestitveni program je **v izdelavi**.

### Časovnica

| Kdaj | Mejnik | Stanje |
|---|---|---|
| 2026 Q3 | Jedro, portal, Outlook add-in, Windows agent, Gmail, dostava | končano |
| 2026-10 | Zasuk v brezplačen model (koda ostane zaprta), licenčna pogodba EULA, Community paket, neobvezna anonimna statistika | končano |
| 2026-10 | Javni Docker image, oznake različic (`1.0.0`, `1.0`, `latest`), stran zahvale `/hvala/` | končano |
| 2026-10 / 11 | Windows namestitveni program (storitev + SQLite + Inno Setup, izdaja na GitHub Releases) | v izdelavi |
| 2026-11 | Javni repozitorij samo za izdaje (EXE, namestitveni paket), prva izdaja `v1.0.0`, objava na LinkedInu | načrtovano |
| 2026-11 / 12 | Posodobitve brez izpada (`update.sh`, samodejni povratek), migracije sheme baze | načrtovano |
| 2027 H1 | Podpis namestitvenega programa, vloge prek Entra skupin, več jezikov v portalu | razmislek |
| 2027 H2 | Visoka razpoložljivost (2 strežnika + PostgreSQL), večnajemniški način za IT-partnerje | razmislek |

### Razmisleki: zahtevnejši problemi in možne rešitve

| Problem | Zakaj je zahteven | Možna rešitev |
|---|---|---|
| **Posodobitve brez izpada** | En strežnik, vsebnik se ob posodobitvi za nekaj sekund ponovno zažene | *Zdaj:* `update.sh` + Caddy `lb_try_duration` (zahtevki počakajo). *Kasneje:* dva strežnika za load balancerjem, skupen PostgreSQL, posodobitev enega po enega |
| **Migracije sheme baze** | Zdaj `EnsureCreated`: ob spremembi modela je potrebna nova baza, kar za živo namestitev ni sprejemljivo | EF Core migracije, samodejna uporaba ob zagonu, kopija baze pred migracijo, preizkus nadgradnje v CI s staro bazo |
| **Windows namestitev z veljavnim HTTPS** | Add-in in Entra zahtevata javno zaupanja vreden certifikat; namestitveni program ne more zaupati samopodpisanemu | Čarovnik prosi za PFX ali nastavi HTTP za obstoječi obratni proxy (IIS/nginx); možna vgradnja ACME odjemalca |
| **Nepodpisan EXE (SmartScreen)** | Windows opozarja pri nepodpisanih programih | Podpisni certifikat (100–400 €/leto) ali podpisovanje prek Azure Trusted Signing; do takrat navodilo na strani zahvale |
| **Preverjanje 50-uporabniške meje brez zaklepa** | Brez omrežne povezave in brez zaklepa je meja le moralna | Opozorilo v portalu (že), neobvezna anonimna statistika (že), komercialni ključ za večje; zavestno brez zaščite pred kopiranjem |
| **Zaščita kode** | Koda je zaprta, a prevedeni .NET programi se dajo razstaviti | Licenčna pogodba prepoveduje obratni inženiring in gostovanje drugim; blagovna znamka; kasneje morebitno odprtje (odprtje je reverzibilno, zapiranje ne) |
| **Varnost ob vdoru v strežnik** | Strežnik bere imenik prek Graph in vstavlja besedilo v vso pošto | Zasilno stikalo `Lockdown`, odstranitev certifikata v Entra, izvoz in brisanje podatkov (že); naslednje: ločeni prikazi pravic za Graph (samo branje), poročilo o integriteti |
| **Podpora in IT-partnerji** | Brez podjetja ni formalnega SLA | Komercialna licenca po povpraševanju, podpora po dogovoru; podjetje šele ob prvem plačilu |
| **Skalabilnost pošiljanja podpisov v velikih organizacijah** | Tisoči uporabnikov hkrati ob jutranjem odpiranju Outlooka | Predpomnilnik podpisov v add-inu (že), HTTP predpomnjenje (ETag), PostgreSQL in vodoravno skaliranje |

