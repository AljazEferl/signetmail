# Licensing

> **Public beta.** During the public beta SignetMail is free with every feature. Pilot companies with more than 50 active users get a free license key for the beta on request (info@signetmail.si). Pricing for after the beta — free self-hosting for smaller organizations, an annual license for larger ones and a monthly subscription for hosting by us — will be announced in advance.

SignetMail is proprietary software (the source code is not published) that is **free for organizations with up to 50 active users**, with every feature included, and it never expires. Above 50 active users, or to offer it to third parties as a hosted service, you need a commercial license: write to info@signetmail.si. The full terms are in the licence agreement (EULA) shipped with the installer.

A person counts as an **active user** when they actually received a signature in the last 30 days. Accounts that never send mail, shared mailboxes nobody uses and stale directory entries cost nothing.

## Community plan (free)

A new installation runs the **Community plan** automatically: no key, no card, no registration.

- all features,
- up to **50 active users**,
- no expiry.

Above 50 active users without a license the portal shows a reminder and the **Pro features** are locked: new or changed **campaigns**, new **AI connections** (MCP), and the **Overview** and **Users** pages. Everything else keeps working — signatures are delivered to every employee, existing campaigns and connections keep running, and signatures, rules and organizations can still be edited. A license key unlocks the Pro features immediately.

## Commercial license

For more than 50 active users (or to offer SignetMail to others as a hosted service). A commercial license includes, for its term:

- all features for the licensed number of users,
- **updates** to new versions,
- **support by e-mail on working days, 8:00–16:00 (CET)**.

Write to info@signetmail.si.

## What happens when a license key or trial ends

SignetMail sits in the path of every outgoing e-mail, so it is built to **fail open**:

| | Behaviour |
|---|---|
| **Published signatures** | Keep working. Users still receive their signature; nothing is removed from e-mails. |
| **Changes in the portal** | Locked: publishing, editing, rules, campaigns, organization data and new access grants return *"The license has expired…"*. |
| **Still possible when locked** | Viewing everything, previews, **disabling** a signature (emergency switch), revoking/granting access, and applying a license key. |
| **Grace period** | A paid license that has just expired has **14 days of grace**: everything works, the portal shows a warning. The built-in trial has no grace period. |

Applying a valid key unlocks the portal immediately.

## Active users and limits

- **Active user** = a person who received a signature (new message) in the last 30 days.
- The count is shown on **License → Active users**.
- Over the limit:
  - *Paid license:* a warning, and changes stay possible up to **20 % above** the limit. Further above that, changes are locked until the license is extended.
  - *Community plan:* a reminder, and the Pro features (campaigns, AI connections, Overview, Users) are locked; all other changes stay possible.
  - *Trial key (issued by the vendor):* changes are locked as soon as its user limit is exceeded.
- Published signatures keep being delivered in all cases.

### Privacy of the count

The server stores only a **salted SHA-256 hash** of the user and the date they last received a signature — never a name, e-mail address or UPN — and deletes entries older than 60 days. The exact count never leaves your server. By accepting the licence terms (installer, and the Owner at first sign-in) you agree to a daily **licence check**: a random installation ID, the version and a *range* for the number of active users (1–10, 11–50, 51–100, 101–250, 251+), never names, e-mail addresses or domains. If it cannot be sent, nothing is locked. See [Configuration](configuration.md).

## Applying a license key

1. Receive the key (a long text starting with `SM1.`) from your supplier.
2. Sign in to the portal as an **Owner**.
3. Open **Administration → License**, paste the key into **License key** and click **Apply key**.

The key is verified on your server with the vendor's public key — **offline**; no internet connection is required. If the key is invalid, damaged or was not issued by the vendor, it is rejected and the current license stays in place. Applying a key is recorded in the [audit log](audit.md).

Alternatively an administrator can place the key in the `SignetMail__License__Key` environment variable (`.env` / compose file). A key applied in the portal takes precedence.

## Plans

| Plan | Meaning |
|---|---|
| **Community** (built-in) | Free, up to 50 active users, all features, no expiry. |
| **Trial** (issued key) | An extended trial issued by the vendor with its own end date and user limit. |
| **Paid** | Valid until a date, with a maximum number of active users. |
| **Internal use** | For the product owner's own use: no expiry, no user limit. |

## Renewal

Renewal is a new key with a later date: apply it on the License page. There is nothing to reinstall and no restart is needed. A reminder appears in the portal when the license is about to end.

## Hosting models

The same license works if you host SignetMail yourself or if a provider runs an instance for you. One installation serves one Entra tenant; companies inside one tenant are modelled as organizations and share the license.

## Frequently asked questions

**Does the server need internet access for the license?** No. Verification is offline.

**Can I move the license to another server?** Yes — apply the same key there. Restore the database backup first so the usage data and trial start move with it.

**Will mail stop if the license expires?** No. Only changes in the portal are locked; signatures already published keep being delivered.

**How do I get more than 50 users?** Write to info@signetmail.si for a commercial license key and apply it on the License page.
