# How SignetMail works

This page explains the moving parts and the life of a signature, from a change in Entra ID to the text at the bottom of an e-mail. Understanding it makes every setting in the rest of the documentation easier to follow.

## Architecture

<figure class="diagram">
<svg viewBox="0 0 860 420" role="img" aria-label="SignetMail architecture: Entra ID feeds the SignetMail server, which delivers signatures to Outlook through the add-in, the Windows agent and an Exchange transport rule; administrators use the portal.">
  <defs>
    <marker id="arr" markerWidth="10" markerHeight="10" refX="8" refY="5" orient="auto"><path d="M0,0 L10,5 L0,10 z" fill="currentColor"/></marker>
  </defs>
  <g fill="none" stroke="currentColor" stroke-width="1.6">
    <rect x="20" y="30" width="190" height="90" rx="10" class="box"/>
    <rect x="335" y="130" width="200" height="150" rx="10" class="box box-main"/>
    <rect x="20" y="300" width="190" height="90" rx="10" class="box"/>
    <rect x="650" y="20" width="190" height="70" rx="10" class="box"/>
    <rect x="650" y="125" width="190" height="70" rx="10" class="box"/>
    <rect x="650" y="230" width="190" height="70" rx="10" class="box"/>
    <rect x="650" y="335" width="190" height="70" rx="10" class="box"/>
    <path d="M210 75 C 270 75, 280 170, 335 175" marker-end="url(#arr)"/>
    <path d="M210 345 C 270 345, 280 245, 335 240" marker-end="url(#arr)"/>
    <path d="M535 170 C 590 170, 600 60, 650 55" marker-end="url(#arr)"/>
    <path d="M535 190 L 650 160" marker-end="url(#arr)"/>
    <path d="M535 230 L 650 265" marker-end="url(#arr)"/>
    <path d="M535 255 C 590 255, 600 360, 650 370" marker-end="url(#arr)" stroke-dasharray="5 4"/>
  </g>
  <g class="lbl" text-anchor="middle" fill="currentColor">
    <text x="115" y="62" font-weight="700">Microsoft Entra ID</text>
    <text x="115" y="84" font-size="12">users, groups, attributes</text>
    <text x="115" y="102" font-size="12">(read via Microsoft Graph)</text>
    <text x="435" y="165" font-weight="700" font-size="17">SignetMail server</text>
    <text x="435" y="190" font-size="12">directory sync · rules</text>
    <text x="435" y="208" font-size="12">Liquid renderer · versions</text>
    <text x="435" y="226" font-size="12">database · audit log</text>
    <text x="435" y="248" font-size="12">portal · add-in host · docs</text>
    <text x="115" y="332" font-weight="700">Admins &amp; editors</text>
    <text x="115" y="354" font-size="12">web portal /portal/</text>
    <text x="115" y="372" font-size="12">(Entra sign-in, roles)</text>
    <text x="745" y="52" font-weight="700">Outlook add-in</text>
    <text x="745" y="72" font-size="12">new Outlook, web, Mac</text>
    <text x="745" y="157" font-weight="700">Windows agent</text>
    <text x="745" y="177" font-size="12">classic Outlook (domain)</text>
    <text x="745" y="262" font-weight="700">Transport rule</text>
    <text x="745" y="282" font-size="12">Exchange, optional (mobile)</text>
    <text x="745" y="367" font-weight="700">Campaign links</text>
    <text x="745" y="387" font-size="12">/c/… clicks by recipients</text>
  </g>
</svg>
<figcaption>Data flows left to right: the directory feeds the server, the server hands the finished signature to whichever channel the sender uses.</figcaption>
</figure>

## The life of a signature

1. **Directory sync.** The server reads users (and, if configured, groups and their members) from Entra ID through Microsoft Graph. It does this at start-up and then every 60 minutes (`SignetMail:Directory:SyncIntervalMinutes`). Directory data is held in memory; nothing about your users is written to the database except access grants and statistics.
2. **A user writes an e-mail.** The Outlook add-in (or the Windows agent) asks the server: *"what is the signature for me?"* The request is authenticated — the add-in uses the user's Outlook sign-in, the agent uses Kerberos.
3. **Choosing the template.** The server evaluates the [rules](rules.md) in order of priority. The first enabled rule whose audience matches the user *and* whose signature has a published version wins. A running [campaign](campaigns.md) may add a banner. If nothing matches, the default signature applies.
4. **Rendering.** The published version of the template is rendered with Liquid using two data sets: `user.*` (from the directory) and `org.*` (from the organization chosen by the rule). All values are HTML-encoded automatically.
5. **Delivery.** The server returns the HTML, a plain-text version and a **hash**. The add-in inserts it into the message; the agent writes it into the Outlook signature folder only when the hash has changed.
6. **Statistics.** If a campaign banner was inserted, a daily counter is incremented. Clicks on the banner pass through `/c/<id>` on your server, which counts the click and redirects.

> **Note.** Users always receive the **published** version. Anything being edited in a draft, or waiting for review, has no effect on real e-mails until an administrator publishes it.

## Key concepts

| Concept | Meaning |
|---|---|
| **Organization** | A node in a tree (for example *Group → Company*). Holds the data used as `org.*` in templates — name, address, logo, colour and any custom fields — and is the unit of access control. Children inherit data from their parent. |
| **Signature (template)** | A named design with up to four parts: *new mail* HTML and text, *reply* HTML and text. Lives in an organization and can be used by that organization and everything beneath it. |
| **Version** | Each publication of a signature creates an immutable, numbered version. Only one version is *live*. You can preview any version and restore it into a draft. |
| **Draft** | The working copy. Saving a draft never changes what users receive. |
| **Rule** | Connects an *audience* (who) to a *signature* and an *organization* (whose data). Rules have priorities and optional validity periods. |
| **Campaign** | A banner with a link, shown in selected people's signatures during a period. |
| **Role** | Viewer, Editor, Admin or Owner, granted on the whole system, an organization (and everything below it) or a single signature. See [Access and roles](access.md). |
| **Hash** | A fingerprint of the rendered signature. It changes only when the content changes, so agents and add-ins can skip needless rewrites. |

## What runs where

SignetMail is a single containerised web application plus a reverse proxy:

- **API container** (`signetmail-api`): ASP.NET Core application. It serves the portal (`/portal/`), the Outlook add-in (`/addin/`), this documentation (`/docs/`), the API (`/api/…`), uploaded logos (`/uploads/…`), campaign redirects (`/c/…`) and a minimal health check (`/health`).
- **Caddy container**: terminates HTTPS, obtains and renews Let's Encrypt certificates automatically, and forwards requests to the API.
- **Database**: SQLite file in the `data/` folder by default (PostgreSQL is supported for larger installations).
- **Microsoft Entra ID**: identity provider for sign-in and the source of directory data.

Everything is reachable on a single host name, which keeps certificates, firewalling and the Outlook add-in manifest simple.
