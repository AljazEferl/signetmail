# SignetMail

*[Slovensko](README.sl.md)*

Central management of e-mail signatures for Microsoft 365, Google Workspace and
on-premises Exchange. Employee data comes from Entra ID, Active Directory or the Google
Directory; the signature is rendered from a template and delivered into Outlook through an
add-in, a Windows agent, a transport rule, or written straight into Gmail — the mail flow
itself stays untouched.

Nobody copies HTML by hand, nobody's title is six months out of date, and a change to a
signature takes one person five minutes instead of an all-staff e-mail.

## Why it exists

Commercial signature managers (Signature 365, CodeTwo, Exclaimer) solve this well and cost
€1–2 per user per month, which is real money for a 40-person company and hard to justify for
something this mechanical. SignetMail does the same core job, is free to run yourself, and
does not route your mail through anybody's cloud: the server reads your directory and hands
the finished signature to the mail client. Mail never leaves your tenant.

## How it works

```
  Entra ID / AD / Google Directory
                │  directory sync (read-only)
                ▼
      ┌───────────────────┐        ┌──────────────────────┐
      │  SignetMail API   │◄───────┤  Portal (React)      │
      │  .NET 10, SQLite  │        │  templates, rules,   │
      │  or PostgreSQL    │        │  versions, campaigns │
      └─────────┬─────────┘        └──────────────────────┘
                │  GET /api/v1/signature  →  { html, text, hash }
     ┌──────────┼───────────┬─────────────────┐
     ▼          ▼           ▼                 ▼
  Outlook    Windows     Exchange          Gmail API
  add-in     agent       transport rule    (Workspace)
  (new       (classic    (phones, mail
   Outlook,   Outlook,    apps without
   web, Mac)  domain)     an add-in)
```

The signature is rendered server-side from a Liquid template and the directory record. The
response carries a `hash` that changes only when the content changes, so clients rewrite
files only when they must.

## Licence

SignetMail is **open source under the [AGPL-3.0](LICENSE)**. Running it inside your own
organization is free and unrestricted — there is no user limit and no paid tier. If you
modify it and let people outside your organization use it over a network, you have to
publish your changes under the same licence.

For those who cannot accept the AGPL — hosting providers, IT partners, closed products,
companies with a policy against copyleft — a [commercial licence](LICENSE-COMMERCIAL.md) is
available (info@signetmail.si).

Copyright, name and logo: [COPYRIGHT.md](COPYRIGHT.md) and [TRADEMARK.md](TRADEMARK.md).
Contributing: [CONTRIBUTING.md](CONTRIBUTING.md). Support: [SUPPORT.md](SUPPORT.md).
Security: [SECURITY.md](SECURITY.md).

**Hosting** at `app.signetmail.si` is a paid service of the author — you pay for the server
and the work of running it, not for the software. Self-hosting is free.

## Documentation

The full documentation (installation, Entra, portal, rules, campaigns, security,
operations, troubleshooting) is in `docs/content/*.md`. It is built into static pages inside
the Docker image and served at `https://<server>/docs/`. Locally: `cd docs && npm ci && npm
run build` (output in `src/SignetMail.Api/wwwroot/docs`); the build also checks every link
and anchor.

## Layout

```
signetmail/
  src/
    SignetMail.Core/            models, Liquid renderer, template-selection rules (shared by API and agent)
    SignetMail.Api/             ASP.NET Core API: directory sync, /api/v1/signature, /health
      templates/default/        signature template (Liquid)
      sample-users.json         test users for local development
    SignetMail.Agent/           Windows agent for classic Outlook
    signetmail-addin/           Outlook add-in (TypeScript) for new Outlook, web and Mac
    signetmail-portal/          management portal (React + Fluent UI), served by the API under /portal/
  tests/
    SignetMail.Core.Tests/      renderer and template tests
    SignetMail.Agent.Tests/     agent tests (formats, file writing, synchronization)
    SignetMail.Api.Tests/       integration tests for the API and portal (permissions, workflow, versions)
  deploy/agent/                 install.ps1 / uninstall.ps1 (Scheduled Task)
  deploy/exchange/              transport rule for messages without the add-in
  deploy/docker/                Dockerfile and docker-compose for a domain-joined server (Kerberos)
  deploy/cloud/                 docker-compose with Caddy for a public server (Let's Encrypt)
  deploy/local/                 docker-compose for Docker Desktop on your own machine (localhost:8443)
  .github/workflows/            CI: build, tests, agent published as an artifact
```

## Running locally

You need the .NET SDK 10.

```bash
dotnet restore
dotnet test
dotnet run --project src/SignetMail.Api
```

In the Development environment the API uses `sample-users.json` and needs no tenant. Open:

- `https://localhost:7180/dev/preview?upn=ana.novak@primer.si` — preview of the full signature
- `https://localhost:7180/dev/preview?upn=ana.novak@primer.si&kind=reply` — short signature
- `https://localhost:7180/health` — synchronization status

Calling the API the way the add-in and the agent do (signing in with the development header):

```bash
curl -k -H "X-SignetMail-Dev-User: marko.kranjc@primer.si" "https://localhost:7180/api/v1/signature?kind=new"
```

Response:

```json
{ "templateId": "default", "kind": "New", "html": "<table …", "text": "Marko Kranjc…", "hash": "3f1c…" }
```

`hash` changes only when the content changes — the agent uses it to decide whether to
rewrite the files.

## Authentication

The `/api/v1/*` endpoints accept three ways of signing in, selected automatically:

| Header | Scheme | Who |
|---|---|---|
| `Authorization: Bearer …` | Entra ID (Microsoft.Identity.Web) | Outlook add-in, admin portal |
| none (`Negotiate` challenge) | Kerberos | Windows agent in the domain |
| `X-SignetMail-Dev-User: upn` | development | `Development` + `EnableDevelopmentAuth` only |

The user is looked up in the directory by `oid` → UPN → `DOMAIN\sAMAccountName`.

## Connecting to Entra ID (production)

1. **App registration** "SignetMail API" in Entra ID.
2. **API permissions → Application → Microsoft Graph → `User.Read.All`**, then *Grant admin
   consent*. To assign signatures to **groups**, add `Group.Read.All` and
   `GroupMember.Read.All` as well (without them the portal shows a warning and assignment by
   group does not work; people and attributes keep working).
3. **Certificates & secrets → Certificates**: upload the public part of the certificate (no
   client secret).
4. In `appsettings.json` (or the environment variables `SignetMail__Graph__…`):

```json
"SignetMail": {
  "Directory": { "Source": "Graph" },
  "Graph": {
    "TenantId": "<tenant-id>",
    "ClientId": "<client-id>",
    "CertificatePath": "/etc/signetmail/signetmail-graph.pfx",
    "CertificatePassword": "<from user-secrets or the environment>"
  }
}
```

On a Windows server you can use `CertificateThumbprint` (store `My`) instead of a file.
Never commit passwords or thumbprints — use `dotnet user-secrets` for local development.

## Portal

The web portal for managing signatures is at `https://<api>/portal/`.

- **Organizations in a tree** (e.g. Acme Group → Acme, TEX …). The data (`org.*` in
  templates: name, address, logo, colour, custom fields) is inherited: a child organization
  sets only what differs.
- **Versioned signatures.** Editing changes the draft only; users always receive the
  **published** version. An editor submits a draft for review, an admin publishes it with a
  comment. Every publication is an immutable version you can inspect and restore. A disabled
  signature is skipped and the next rule applies.
- **Live preview** while typing, for any person in the directory and any organization.
- **Rules**: who (company, department, e-mail suffix) gets which signature with which
  organization's data. The *Who gets which signature* page shows the outcome for a chosen
  person before you change anything.
- **Access at three levels**: the whole system, an organization (including everything below
  it), or a single signature.

| Role | May |
|---|---|
| Viewer | view signatures, rules, campaigns and statistics, previews |
| Editor | edit drafts, submit for review, restore a version into a draft, **prepare campaigns** (an Admin approves them) |
| Admin | publish, disable, delete, rules, **approve campaigns**, organization data, child organizations, access (up to Admin) |
| Owner | everything, including top-level organizations and global access (global role only) |

The effective role is the highest of the global role, the role on the organization or any of
its parents and (for a signature) the role on that signature. The permission table is in the
portal on the *Access* page.

**Recommended split:** a small group of Admins (or Owners) at the top of the tree for
publishing and rules; editors (marketing, communications) get the Editor role on *their
organization* (which covers everything below it) or on *individual signatures* only;
everyone else who needs to see something gets Viewer. An Editor never releases anything to
users on their own: a signature is published by an Admin after review, and an Editor's
campaign is approved by an Admin (every change by the Editor voids the approval).

**Roles for groups (Entra):** a role can be assigned to a security group instead of to each
person. In *Access*, enter the group's object ID (Entra → Groups → Object Id); every member
of the group gets the role. For this the token must contain groups: in the app registration,
*Token configuration → Add groups claim → Security groups* (for the *Access* token),
preferably *Groups assigned to the application* so there are not too many. If a person is in
too many groups, Entra omits the list (the limit is around 200); the portal shows a warning
and only the role assigned to the person directly applies.

- **Audit trail**: every change (who, when, what), for the owner and organization admins.

The data lives in a database (SQLite by default, `src/SignetMail.Api/data/signetmail.db`;
PostgreSQL for production: `SignetMail:Database:Provider = Postgres`). On first start an
empty database is seeded from the `templates/` folder and the `Organization`,
`Organizations` and `Rules` settings; after that those settings are no longer used. Owners
from `SignetMail:Portal:Owners` get the Owner role on every start (that is how you sign in
to a new system at all). A new installation (Production) starts with a single organization
**My company**, which you rename and fill in from the portal (*Organizations*); the sample
organizations and rules exist only in `appsettings.Development.json`.

**Logo:** on an organization, click *Upload image* (PNG, JPEG or GIF up to 1 MB; SVG is not
supported because mail clients do not render it), then *Save*. The image is stored in
`data/uploads/` (`SignetMail:Portal:UploadsPath`, inside the volume under Docker) and is
public at `https://<server>/uploads/<hash>.png`, because the recipient's mail client loads
it directly — so the server has to be reachable from the internet (on `localhost`,
recipients do not see the logo). Images are not deleted when an organization is deleted; the
file name is a content hash, so the same image is never stored twice.

### Locally

```powershell
cd src\signetmail-portal
npm install
npm run build              # builds into src\SignetMail.Api\wwwroot\portal
cd ..\..
dotnet run --project src\SignetMail.Api --launch-profile SignetMail.Api
```

Open `https://localhost:7180/portal/` and sign in as `ana.novak@primer.si` (an owner in
`appsettings.Development.json`; passwordless development sign-in works only in the
Development environment). For development with hot reload: `npm run dev`
(`http://localhost:5173/portal/`, calls are proxied to the API).

### Signing in with Entra ID

One app registration covers both the portal and the API:

1. **Entra ID → App registrations → New registration**: name `SignetMail`, *Accounts in this
   organizational directory only*.
2. **Authentication → Add a platform → Single-page application**: redirect URI
   `https://<api>/portal/`.
3. **Expose an API**: Application ID URI `api://<client-id>`, scope `access_as_user`
   (*Admins and users*, e.g. "Access SignetMail").
4. **API permissions → Add → My APIs → SignetMail → access_as_user**, then *Grant admin
   consent*.
5. **Manifest**: `"requestedAccessTokenVersion": 2` (v2 tokens contain `preferred_username`).
6. API settings:

```json
"AzureAd": {
  "Instance": "https://login.microsoftonline.com/",
  "TenantId": "<tenant-id>",
  "ClientId": "<client-id>"
},
"SignetMail": {
  "Portal": {
    "Owners": [ "your.name@company.com" ],
    "ClientId": "<client-id>",
    "TenantId": "<tenant-id>",
    "ApiScope": "api://<client-id>/access_as_user"
  }
}
```

The portal reads these settings from `/portal/config.json`, so one build works in every
environment. Roles are not managed in Entra ID but in the portal (*Access*), bound to a UPN
or an Entra object id.

## Campaigns and privacy (GDPR)

A campaign is a banner (an image with a link) appended to the signature of selected people
for a chosen period. It is configured in the portal under **Campaigns**; the audience is
defined by the same criteria as the rules (company, department, e-mail suffix), and a user
gets at most one banner (the lower priority wins). The signature updates itself when a
campaign starts and ends (the banner is part of the signature hash). The image needs an
https address (http only for localhost) and can also be uploaded in the portal.

**What is measured**

| Number | How it is produced |
|---|---|
| Inserted | How many times the API returned a signature carrying this banner for a new message (add-in, agent). An exact number, reflecting the sender's side. |
| Clicks | The banner points at `/c/<id>`: the server counts the click and redirects to the target with `utm_source=email-signature`, `utm_medium=email`, `utm_campaign=<label>`. Existing `utm_*` values are kept. Human clicks are separated from security link scanners, previews and bots (by user agent and method), so they are slightly conservative. |
| Click rate | clicks / inserted |

The redirect keeps working and counting after a campaign ends, because old mail stays in
mailboxes; deleting the campaign stops the link working. The statistics are in the portal (a
chart of the last 30 days) and as CSV (`/api/portal/campaigns/<id>/stats.csv`). Campaigns are
managed by an organization Admin; the statistics are visible to anyone with a role (Viewer
and above) in the organization.

**Opens are deliberately not measured**: a tracking pixel is unreliable (Apple Mail fires it
for everything, Outlook blocks images by default, Gmail caches them) and it means processing
data about recipients.

**Privacy by design**

- The database holds only daily totals per campaign (`CampaignStats`: campaign, UTC day,
  inserted, clicks). No IP address, user agent, cookie, name or recipient e-mail address.
- The redirect sets no cookies and sends `Referrer-Policy: no-referrer` and
  `Cache-Control: no-store`; the user agent is read in memory only, to tell bots apart. The
  target address is stored with the campaign, not taken from the request, so there is no
  open redirect.
- Because nobody is tracked individually and nothing is stored on the recipient's device,
  this normally does not amount to processing recipients' personal data and no consent is
  needed. That is a technical design, not a legal opinion: leave the legal assessment (and
  any record of processing activities or notice on the landing page) to your data protection
  officer. The marketing landing page has its own rules (analytics, cookies) independently
  of SignetMail.
- For senders (employees), only the total number of campaign insertions is recorded, never
  per person. Creating, editing and deleting campaigns is in the audit trail.

## Templates

Every template is a folder under `src/SignetMail.Api/templates/`:

| File | |
|---|---|
| `new.html.liquid` | required — the full signature |
| `new.txt.liquid` | required — the text version |
| `reply.html.liquid` | optional — short signature for replies |
| `reply.txt.liquid` | optional |

Since the portal was introduced, templates are edited there; the `templates/` folder only
seeds an empty database.

Available are `user.*` (`displayName`, `jobTitle`, `department`, `companyName`,
`officeLocation`, `mail`, `mobilePhone`, `businessPhone`, `ext.ext1`…`ext.ext15`) and
`org.*` (from `SignetMail:Organization`). Every value is HTML-encoded automatically. Empty
fields are `nil`, so `{% if user.mobilePhone %}` hides the line when there is no phone
number.

HTML for Outlook: tables only, all CSS inline, images with an absolute `https://` URL and
`width`/`height`.

Who gets which template is decided by `SignetMail:Rules` (first match wins):

```json
"Rules": [
  { "TemplateId": "finance", "Department": "Finance" },
  { "TemplateId": "group", "UpnSuffix": "@acme-group.com" },
  { "TemplateId": "default" }
]
```

## Windows agent

An agent for **classic Outlook** on domain-joined machines. On every run it:

1. calls `GET /api/v1/signature?kind=new` and `?kind=reply` as the signed-in user (Kerberos,
   no passwords)
2. if the `hash` changed or files are missing, writes into `%APPDATA%\Microsoft\Signatures`:
   `SignetMail.htm` (UTF-8), `SignetMail.txt` (UTF-16) and `SignetMail.rtf`, and the same for
   `SignetMail Reply`
3. sets `NewSignature` and `ReplySignature` in
   `HKCU\Software\Microsoft\Office\16.0\Common\MailSettings`
4. sets `DisableRoamingSignaturesTemporaryToggle = 1` in
   `HKCU\Software\Microsoft\Office\16.0\Outlook\Setup`, so Outlook does not overwrite the
   signatures from the cloud

Everything is in HKCU and the user profile, so the agent needs no admin rights.
Log and state: `%LOCALAPPDATA%\SignetMail\agent.log`, `state.json`.

### Publishing and installing

```bash
dotnet publish src/SignetMail.Agent -c Release -r win-x64 -o artifacts/agent
```

You get a single `SignetMail.Agent.exe` (no dependency on an installed .NET). CI publishes it
on every push as the artifact `signetmail-agent-win-x64` together with the scripts.
Installation (as admin):

```powershell
.\install.ps1 -ApiUrl https://signetmail.example.local/
```

The script copies the agent to `C:\Program Files\SignetMail\Agent` and creates the task
`\SignetMail\SignetMail Agent`, which runs for every user at sign-in and then every 4 hours.
For Intune: a Win32 app with the command
`powershell -ExecutionPolicy Bypass -File install.ps1 -ApiUrl …`, removal with
`uninstall.ps1`.

Trying it by hand on your own machine:

```cmd
SignetMail.Agent.exe --api-url https://signetmail.example.local/ --dry-run
type %LOCALAPPDATA%\SignetMail\agent.log
```

Arguments: `--config path`, `--api-url url`, `--force` (write regardless of the hash),
`--dry-run` (change nothing).

### Kerberos on the API side

For a Windows client to get a Kerberos ticket for the API, the service account the API runs
under needs an SPN registered for the name the agent calls:

```cmd
setspn -S HTTP/signetmail.example.local CORP\svc-signetmail
```

On Linux the API also needs a keytab for that SPN (`KRB5_KTNAME`). Without an SPN, Windows
falls back to NTLM or the sign-in fails.

## Outlook add-in

An add-in for **new Outlook for Windows, Outlook on the web and Mac**, where the agent does
not work.

- **Automatic:** on a new message, reply or forward, Outlook runs
  `onNewMessageComposeHandler`, which fetches the signature from the API and inserts it with
  `setSignatureAsync` (new message = full, reply = short signature)
- **Manual:** the *Signature* button in the ribbon opens a task pane with a preview and
  insert buttons
- **Offline:** the last signature is kept in `roamingSettings`; if the API is unreachable,
  the stored one is inserted
- **`X-SignetMail` header:** marks a message as signed, so the transport rule does not sign
  it a second time
- the user's own manual Outlook signature is disabled (`disableClientSignatureAsync`) so
  there are never two

**Sign-in:** the add-in authenticates to the API with **Nested App Auth** (MSAL inside
Outlook): it uses the account the user is already signed in with, without an extra window.
The automatic run on a new message only attempts a silent sign-in; the task pane may open a
sign-in window. Classic Outlook (the JS-only runtime) does not support NAA — there the
Windows agent inserts the signature. Without sign-in (locally) the development header is used
with the e-mail address from Outlook.

At startup the add-in reads `config.json` next to its pages (API address, sign-in). On the
server, the API assembles it from the same settings as the portal, so the same build works at
any address.

### Installing into a tenant (hosted on the API)

1. In the app registration, **Authentication → Single-page application**, add the redirect
   URI `brk-multihub://<server name>` (e.g. `brk-multihub://app.signetmail.si`). This is
   required for NAA.
2. **Microsoft 365 admin center → Settings → Integrated apps → Upload custom apps → Office
   Add-in → Provide link to the manifest file:** `https://<server name>/addin/manifest.xml`,
   assign to users or a group. It can take a few hours to appear in Outlook (for a quick
   test: *Get Add-ins → My add-ins → Add from URL*).

### Local test with a personal @outlook.com account

You need Node.js 22 and the API running locally.

1. **Add yourself to `src/SignetMail.Api/sample-users.json`** with `userPrincipalName` = your
   @outlook.com address (locally only, do not commit), then start the API:
   ```powershell
   dotnet run --project src\SignetMail.Api --launch-profile SignetMail.Api
   ```
   The API certificate has to be trusted: `dotnet dev-certs https --trust`.

2. **Build and run the add-in** (another terminal):
   ```powershell
   cd src\signetmail-addin
   npm install
   npm start
   ```
   On the first run Windows asks whether you trust the development certificate for
   `localhost` — accept. Check that `https://localhost:3000/taskpane.html` opens in a browser
   without a warning.

3. **Sideload the add-in** into Outlook on the web (`outlook.live.com`) or new Outlook with an
   @outlook.com account: *Apps / Get Add-ins → My add-ins → Custom add-ins → Add a custom
   add-in → Add from file* → `src\signetmail-addin\dist\manifest.xml`.

4. **New message → the Signature button** in the ribbon → *Insert signature*. The task pane
   shows the preview and the hash. Automatic insertion on a new message depends on the client
   and the account type; the button works everywhere.

Gmail accounts in new Outlook do not support add-ins.

### Building for another address

```powershell
$env:SIGNETMAIL_ADDIN_URL="https://addin.example.com"; $env:SIGNETMAIL_API_URL="https://signetmail.example.com/"; npm run build
```

`dist/manifest.xml` then has every URL set to that address. On every push, CI checks the
add-in (typecheck, tests, Microsoft's manifest validation) and publishes `dist/` as the
artifact `signetmail-addin-dev`.

## Signatures for mail sent from a phone (transport rule)

Outlook for iOS/Android and the built-in mail apps do not run add-ins. For those messages,
Exchange Online can add the signature on the server:

- the add-in adds the header `X-SignetMail: new; <hash>` to every message it signs
- the rule `deploy/exchange/Set-SignetMailTransportRule.ps1` adds a signature only to
  messages **without** that header, so no message ever carries two signatures

```powershell
Connect-ExchangeOnline
# start in Audit mode (logs to message trace only) and only for the pilot group
.\deploy\exchange\Set-SignetMailTransportRule.ps1 -SenderGroup signetmail-pilot@example.com -Mode Audit -WhatIf
.\deploy\exchange\Set-SignetMailTransportRule.ps1 -SenderGroup signetmail-pilot@example.com -Mode Audit
```

Limits imposed by Exchange:

- the signature lands at the **bottom of the whole message** (below quoted text as well) and
  the sender never sees it
- tokens (`%%DisplayName%%`, `%%Title%%`, `%%Phone%%`, `%%MobilePhone%%` …) leave an empty
  field empty; the script rejects unknown tokens and HTML over 5000 characters
- signed or encrypted messages stay unsigned (`ApplyHtmlDisclaimerFallbackAction Ignore`)
- **do not include Windows agent users** — the agent cannot add the header, so they would get
  two signatures. Limit the rule with `-SenderGroup` to users who have the add-in (which also
  works in classic Outlook).

## Docker

The API is available as a Docker image (Linux, unprivileged user, GSSAPI for Kerberos):

```bash
docker build -f deploy/docker/Dockerfile -t signetmail-api .
docker run --rm -p 8080:8080 signetmail-api      # sample users, http://localhost:8080/health
```

On every pull request, CI builds the image and runs a smoke test (HTTP and HTTPS with a
mounted certificate, `/health`, 401 with a Negotiate challenge, development endpoints
disabled, the static logo, not running as root). After a merge into `main` it is published to
the GitHub Container Registry as `ghcr.io/aljazeferl/signetmail-api:latest` and
`:sha-<commit>`.

The image contains the portal as well (`/portal/`); the database lives in `/app/data` (a
volume).

Production deployment: `deploy/docker/docker-compose.yml` (TLS directly in Kestrel, Entra
ID/Graph, a Kerberos keytab, your own configuration and templates through mounted files) and
`.env.example`. The image is public (`ghcr.io/aljazeferl/signetmail-api`), no sign-in needed.
For production you can pin a version (`SIGNETMAIL_VERSION=1.0.0`).

## Docker on your own machine (with a real tenant)

`deploy/local/`: the API, the portal and the add-in in Docker at `https://localhost:8443` with
a trusted development certificate. The image is built from a copy of the repository, without
GHCR. For testing in Outlook on the same machine (Outlook on the web or new Outlook);
recipients do not see logos served from `localhost`.

```powershell
cd deploy\local
.\setup.ps1 -TenantId <tenant-id> -ClientId <client-id> -Owner <your UPN>
docker compose up -d --build
```

The script creates `certs\https.pfx` (localhost), `certs\graph.pfx` + `graph.cer` (Graph) and
`.env`, then prints what to add in Entra: `graph.cer` under *Certificates*, and
`https://localhost:8443/portal/` plus `brk-multihub://localhost:8443` under *Single-page
application*. Add-in: download `https://localhost:8443/addin/manifest.xml` and add it in
Outlook as a file (*Add from URL* does not work, because Microsoft cannot reach `localhost`).
To update: `git pull`, then `docker compose up -d --build`; the database stays in the
`signetmail-data` volume.

## Deploying to the cloud (e.g. Hetzner)

`deploy/cloud/`: Caddy with an automatic Let's Encrypt certificate in front of the API. It
serves the API, the portal (`/portal/`) and the Outlook add-in (`/addin/`) at one address. No
Kerberos (for the Windows agent in a domain, see `deploy/docker`).

1. **DNS:** an `A` (and `AAAA`) record `app.<domain>` → the server's IP. Ports 80 and 443
   open.
2. **On the server** (Docker with the compose plugin):
   ```bash
   mkdir -p ~/signetmail && cd ~/signetmail
   # from the repository: deploy/cloud/docker-compose.yml, Caddyfile, .env.example, setup.sh
   cp .env.example .env && nano .env        # SIGNETMAIL_HOST, ENTRA_*, PORTAL_OWNER, GRAPH_CERT_PASSWORD
   ./setup.sh                               # data/ and certs/graph.pfx + graph.cer
   docker compose up -d
   ```
3. **Entra ID** (the SignetMail registration):
   - *Certificates & secrets → Upload* `certs/graph.cer` (directory read through Graph,
     `User.Read.All`; for groups also `Group.Read.All` + `GroupMember.Read.All`)
   - *Authentication → Single-page application*: `https://<name>/portal/` and
     `brk-multihub://<name>`
4. Check `https://<name>/health` (the number of users from the tenant), signing in at
   `https://<name>/portal/` and the add-in from `https://<name>/addin/manifest.xml`.

To update: `docker compose pull && docker compose up -d`. The database is in `data/` — back
that folder up.

## Roadmap

- [x] Core: renderer, rules, sync from Graph, `/signature`, `/health`
- [x] Windows agent (`SignetMail.Agent`): writing to `%APPDATA%\Microsoft\Signatures`, the
      registry, a Scheduled Task
- [x] Outlook add-in (`signetmail-addin`): `OnNewMessageCompose` + `setSignatureAsync`, task
      pane, cache
- [x] Add-in sign-in with Entra ID (NAA) instead of the development header
- [x] Cloud deployment: Caddy + Let's Encrypt, add-in hosted on the API
      (`/addin/manifest.xml`)
- [x] Portal: organizations with inheritance, versioned signatures with approval, rules,
      roles, audit (SQLite/PostgreSQL)
- [x] Google Workspace: directory sync and delivery through the Gmail API
- [x] Uploading logos into the portal (`/uploads/`) instead of external URLs
- [x] Transport rule with an `X-SignetMail` exception for mobile devices
- [x] Docker image + Kerberos keytab for Linux hosting
- [ ] Database schema migrations (currently `CREATE TABLE IF NOT EXISTS` with explicit
      column helpers)
- [ ] Roles through Entra groups (currently individual UPNs / object ids)
- [ ] Images in signatures as local files (`Name_files`) for the agent

## Status

**December 2026.** The product is in **public beta** and in production at one customer. The
Docker deployment is ready; the source code is published under the AGPL-3.0, and hosting at
`app.signetmail.si` is offered as a paid service. The Windows installer is still in progress.

| When | Milestone | State |
|---|---|---|
| 2026 Q3 | Core, portal, Outlook add-in, Windows agent, Gmail, delivery | done |
| 2026-10 | Free model, Community plan, optional anonymous statistics | done |
| 2026-10 | Public Docker image, version tags (`1.0.0`, `1.0`, `latest`) | done |
| 2026-11 | Public releases repository, first release `v1.0.0`–`v1.3.0` | done |
| 2026-11 | Isolated per-pilot instances on the hosted server, self-service pilot signup | done |
| 2026-12 | Open source under the AGPL-3.0, no user limit | done |
| 2026-12 | Windows installer (service + SQLite + Inno Setup, released on GitHub Releases) | in progress |
| 2027 H1 | Signing the installer, roles through Entra groups, more languages in the portal | considering |
| 2027 H2 | High availability (2 servers + PostgreSQL), multi-tenant mode for IT partners | considering |

### The harder problems, and how they are handled

| Problem | Why it is hard | Approach |
|---|---|---|
| **Updates without downtime** | One server; the container restarts for a few seconds on an update | *Now:* `update.sh` + Caddy `lb_try_duration` (requests wait). *Later:* two servers behind a load balancer, a shared PostgreSQL, updated one at a time |
| **Database schema migrations** | Tables are created with `CREATE TABLE IF NOT EXISTS`, so a new column needs an explicit `ALTER` helper and is easy to forget — a live installation must never need a fresh database | EF Core migrations applied on start, a copy of the database before migrating, an upgrade test in CI against an old database |
| **Windows installation with valid HTTPS** | The add-in and Entra require a publicly trusted certificate, and an installer cannot make a self-signed one trusted | A wizard that asks for a PFX, or configures HTTP behind an existing reverse proxy (IIS/nginx); possibly an embedded ACME client |
| **Unsigned EXE (SmartScreen)** | Windows warns about unsigned programs | A signing certificate (€100–400/year) or signing through Azure Trusted Signing; until then, instructions on the thank-you page |
| **Security if the server is breached** | The server reads the directory through Graph and inserts text into all outgoing mail | A `Lockdown` kill switch, removing the certificate in Entra, exporting and deleting the data (all present); next: separate read-only Graph views, an integrity report |
| **Support and IT partners** | Without a company there is no formal SLA | A commercial licence on request, support by agreement |
| **Scaling signature delivery in large organizations** | Thousands of users at once when Outlook opens in the morning | A signature cache in the add-in (present), HTTP caching (ETag), PostgreSQL and horizontal scaling |
