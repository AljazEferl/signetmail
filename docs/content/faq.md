# FAQ

## General

**Do users have to do anything?**
No. The add-in or agent inserts the signature automatically. Users only need Outlook signed in with their work account.

**Where does the data in the signature come from?**
From Microsoft Entra ID (name, title, department, phone, e-mail, company, office, extension attributes) and from the organization data you maintain in the portal. To change a user's title, change it in Entra ID / AD.

**How quickly do changes reach users?**
Publishing takes effect with the user's next new message (add-in) or the agent's next run (at sign-in and every 4 hours). Directory changes are picked up at the next sync (every 60 minutes).

**Can different people get different signatures?**
Yes, through [rules](rules.md): by Entra group, individual people, company, department or e-mail domain.

**Can I use my existing signature design?**
Yes — [import it](signatures.md#importing-an-existing-signature) or paste your HTML.

**Can I have a different signature for replies?**
Yes. Fill the *Replies and forwards* tab; if it is empty, the new-mail signature is used.

**Can I use several languages?**
Create one signature per language and select them with rules, or store the translated title in an extension attribute (for example `extensionAttribute3`) and print `{{ user.ext.ext3 }}`.

**Does it support shared mailboxes?**
Signatures are chosen by the identity of the person signed in to Outlook. Test shared mailboxes in your pilot and decide per case whether the add-in or the transport rule covers them.

## Licensing

**Is there a free trial?** You do not need one: self-hosting is free under the AGPL-3.0, with every feature and no user limit. A trial applies only to hosting by us. See [Licensing](licensing.md).

**What happens when the license expires?** Published signatures keep working; only changes in the portal are locked until a new key is applied.

## Users and access

**Who can publish signatures?**
Admins and Owners. Editors prepare drafts and submit them for review.

**A colleague can't sign in.**
They need an Entra account, a SignetMail role (*Access* page) and, if enabled, an assignment on the Enterprise application. See [Troubleshooting](troubleshooting.md#sign-in-and-access).

**Can I limit the portal to the office network?**
Yes: set `PORTAL_ALLOWED_IPS` in `.env`. The add-in and the click redirect remain public because Microsoft and recipients must reach them.

## Campaigns and privacy

**Are e-mail opens tracked?**
No, deliberately. Only insertions and clicks are counted, as daily totals without personal data.

**Why are my click numbers lower than my analytics?**
SignetMail filters link scanners and bots from counts. Your web analytics may count them.

## Technical

**Which Outlook versions are supported?**
New Outlook for Windows, Outlook on the web and Outlook for Mac through the add-in; classic Outlook for Windows through the add-in (where supported) or the agent. Mobile apps through the optional transport rule (automatic insertion by the add-in in Outlook for iOS/Android is in progress).

**What if the SignetMail server is down?**
The add-in inserts the last cached signature. The agent leaves the existing signature files in place. No e-mail is blocked, because SignetMail is not in the mail path (except the optional transport rule, which is Exchange-side).

**Where is the data stored?**
In the `data/` folder on your server: SQLite database and uploaded images. Nothing is sent to third parties; the only outbound connections are to Microsoft (sign-in and Graph) and Let's Encrypt, plus the daily licence check the Owner accepts with the licence terms (see [Licensing](licensing.md)).

**Can it run for several customers?**
By default one instance serves one Entra tenant; several companies inside **one** tenant are modelled as organizations in the tree. For companies in **different** tenants, either run one instance per tenant or use the hosted-service mode (`MultiTenant`, see [Configuration](configuration.md)), where one server keeps each tenant's data fully separate.

**How do I get the Windows agent?**
As `SignetMail-Agent-win-x64.zip` in the [latest release](https://github.com/AljazEferl/signetmail-releases/releases/latest); see [Windows agent](delivery.md#windows-agent).

**Is there an API?**
`/api/v1/signature` serves the signed-in user's own signature to the add-in and agent. The portal API under `/api/portal/` is internal and may change.

## Glossary

| Term | Meaning |
|---|---|
| **Entra ID** | Microsoft's cloud identity service (formerly Azure AD). |
| **Graph** | Microsoft Graph, the API used to read users and groups. |
| **UPN** | User principal name, the sign-in name such as `jane@example.com`. |
| **NAA** | Nested App Auth: silent sign-in for Office add-ins. |
| **SPN** | Service principal name, needed for Kerberos. |
| **Liquid** | The templating language used in signatures. |
| **Hash** | Fingerprint of a rendered signature; changes only when content changes. |
| **Slug** | Short unique identifier in lowercase letters, digits and hyphens. |
