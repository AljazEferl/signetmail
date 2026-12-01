# Licensing

SignetMail is **open source under the [GNU AGPL-3.0](https://www.gnu.org/licenses/agpl-3.0.html)**. The source code is at [github.com/AljazEferl/signetmail](https://github.com/AljazEferl/signetmail).

**Running it inside your own organization is free, with no user limit and no obligations.** Install it, change it, write your own templates — you owe nothing and you publish nothing, however many employees you have.

The AGPL asks for something back only if you **modify SignetMail and then let people outside your organization use it over a network**, or if you **distribute it** as part of something else. Then your version has to be published under the AGPL too.

A **commercial license** (info@signetmail.si) removes those obligations. You need one if you want to offer SignetMail to third parties as a closed hosted or managed service, ship it inside a closed-source product, or if your policy does not allow AGPL software — or if you need a warranty and contractual support, which the AGPL does not give.

**Hosting by us** at `app.signetmail.si` is a separate, paid service: the price covers the server and its operation, not the software. Self-hosting is always free.

## License keys

A key is **not needed** to run SignetMail. Keys exist for two things:

- customers of a **commercial license**, whose terms are recorded in the key (end date, number of users, support);
- **trial keys** issued by the vendor for a pilot.

Without a key the installation runs the built-in **Community** plan: every feature, no expiry, no lock. Above 50 active users the portal shows a reminder and the **Pro features** (campaigns, AI connections, the Overview and Users pages) are not shown. Signature delivery is never affected and every other change in the portal stays possible.

A person counts as an **active user** when they actually received a signature in the last 30 days. Accounts that never send mail, shared mailboxes nobody uses and stale directory entries cost nothing.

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
| **Community** (built-in, no key) | Free under the AGPL, no expiry; Pro features shown up to 50 active users. |
| **Trial** (issued key) | An extended trial issued by the vendor with its own end date and user limit. |
| **Paid** | Valid until a date, with a maximum number of active users. |
| **Internal use** | For the product owner's own use: no expiry, no user limit. |

## Renewal

Renewal is a new key with a later date: apply it on the License page. There is nothing to reinstall and no restart is needed. A reminder appears in the portal when the license is about to end.

## Hosting models

Self-hosting is free under the AGPL. A provider who runs an instance for you under their own name, with their own changes, needs either to publish those changes or to hold a commercial license. One installation serves one Entra tenant; companies inside one tenant are modelled as organizations and share the license.

## Frequently asked questions

**Does the server need internet access for the license?** No. Verification is offline.

**Can I move the license to another server?** Yes — apply the same key there. Restore the database backup first so the usage data and trial start move with it.

**Will mail stop if the license expires?** No. Only changes in the portal are locked; signatures already published keep being delivered.

**Do I have to pay above 50 users?** No. Self-hosting is free under the AGPL at any size. A key only brings back the Pro features and adds contractual support — write to info@signetmail.si.

**Can I remove the license check from my own build?** Yes, the AGPL allows it. Then please also rename your build, see the trademark notice in the repository.
