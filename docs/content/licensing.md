# Licensing

SignetMail is **source-available** under the [Business Source License 1.1](https://github.com/AljazEferl/signetmail/blob/main/LICENSE). It is **free for organizations with up to 50 active users**, with every feature included, and it never expires. Above 50 active users, or to offer it to third parties as a hosted service, you need a commercial license: write to info@signetmail.si. Each version automatically becomes Apache 2.0 licensed on its change date (four years at most).

A person counts as an **active user** when they actually received a signature in the last 30 days. Accounts that never send mail, shared mailboxes nobody uses and stale directory entries cost nothing.

## Community plan (free)

A new installation runs the **Community plan** automatically: no key, no card, no registration.

- all features,
- up to **50 active users**,
- no expiry and no lock.

If you go above 50 active users the portal shows a reminder with the contact address. **Nothing is locked or removed**: this is an honour-system limit, so the signature of every employee keeps working.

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
  - *Community plan:* a reminder only; changes are never locked.
  - *Trial key (issued by the vendor):* changes are locked as soon as its user limit is exceeded.
- Published signatures keep being delivered in all cases.

### Privacy of the count

The server stores only a **salted SHA-256 hash** of the user and the date they last received a signature — never a name, e-mail address or UPN — and deletes entries older than 60 days. SignetMail does not contact any license server, so the exact count never leaves your server. The only exception is the optional, opt-in [anonymous statistics](configuration.md) an Owner may allow: they contain a random installation ID, the version and a range for the number of users, never names or addresses.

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
