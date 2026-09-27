# SignetMail

Centralno upravljanje e-poštnih podpisov za Microsoft 365 in on-prem Exchange.
Podatki pridejo iz Entra ID / AD, podpis se ustvari iz predloge in dostavi v Outlook
prek treh kanalov: Outlook add-in, Windows agent in (kasneje) transportno pravilo.

## Struktura

```
signetmail/
  src/
    SignetMail.Core/          modeli, Liquid renderer, pravila za izbiro predloge (deli ga API in agent)
    SignetMail.Api/           ASP.NET Core API: sinhronizacija imenika, /api/v1/signature, /health
      templates/default/ predloga podpisa (Liquid)
      sample-users.json  testni uporabniki za lokalni razvoj
  tests/
    SignetMail.Core.Tests/    xUnit testi rendererja in predlog
  .github/workflows/     CI (build + test ob vsakem pushu)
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
2. **API permissions → Application → Microsoft Graph → `User.Read.All`**, nato *Grant admin consent*.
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

## Predloge

Vsaka predloga je mapa v `src/SignetMail.Api/templates/`:

| Datoteka | |
|---|---|
| `new.html.liquid` | obvezno — polni podpis |
| `new.txt.liquid` | obvezno — tekstovna verzija |
| `reply.html.liquid` | neobvezno — kratek podpis za odgovor |
| `reply.txt.liquid` | neobvezno |

Na voljo so `user.*` (`displayName`, `jobTitle`, `department`, `companyName`, `officeLocation`,
`mail`, `mobilePhone`, `businessPhone`, `ext.ext1`…`ext.ext15`) in `org.*` (iz `SignetMail:Organization`).
Vse vrednosti se v HTML samodejno kodirajo. Prazna polja so `nil`, zato `{% if user.mobilePhone %}`
skrije vrstico, če telefona ni.

HTML za Outlook: samo tabele, ves CSS inline, slike z absolutnim `https://` URL-jem in `width`/`height`.

Katero predlogo dobi kdo, določajo `SignetMail:Rules` (prvo ujemanje zmaga):

```json
"Rules": [
  { "TemplateId": "finance", "Department": "Finance" },
  { "TemplateId": "group", "UpnSuffix": "@primer.si" },
  { "TemplateId": "default" }
]
```

## Načrt

- [x] Jedro: renderer, pravila, sinhronizacija iz Graph, `/signature`, `/health`
- [ ] Windows agent (`SignetMail.Agent`): zapis v `%APPDATA%\Microsoft\Signatures`, register, Scheduled Task
- [ ] Outlook add-in (`signetmail-addin`): `OnNewMessageCompose` + `setSignatureAsync`
- [ ] PostgreSQL za predloge in pravila, admin portal (React + Fluent UI)
- [ ] Transportno pravilo z izjemo `X-SignetMail` za mobilne naprave
- [ ] Docker image + Kerberos keytab za Linux gostovanje
