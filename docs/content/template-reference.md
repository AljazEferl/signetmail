# Template reference

Signatures are written in **HTML** with **Liquid** placeholders. Liquid is a simple, safe templating language: it can print values, test conditions and loop over lists, but it cannot run code or access the server.

## Printing values

Wrap a variable in double braces:

```liquid
<b>{{ user.displayName }}</b>
```

Every printed value is **HTML-encoded automatically**, so a name containing `<` or `&` can never break or inject markup. You do not need (and should not use) an escape filter.

A variable without a value is *empty* (`nil`): it prints nothing and counts as false in conditions.

## User data — `user.*`

Read from Microsoft Entra ID.

| Variable | Entra attribute | Example |
|---|---|---|
| `user.displayName` | Display name | Jane Doe |
| `user.givenName` | First name | Jane |
| `user.surname` | Last name | Doe |
| `user.jobTitle` | Job title | Head of Sales |
| `user.department` | Department | Sales |
| `user.companyName` | Company name | Example Ltd. |
| `user.officeLocation` | Office | Ljubljana |
| `user.mail` | E-mail address | jane.doe@example.com |
| `user.upn` | User principal name | jane.doe@example.com |
| `user.mobilePhone` | Mobile phone | +386 41 123 456 |
| `user.businessPhone` | Business phone | +386 1 234 5678 |
| `user.fax` | Fax | +386 1 234 5679 |
| `user.streetAddress` | Street (the person's own office address) | Dunajska cesta 1 |
| `user.postalCode` | Postcode | 1000 |
| `user.city` | City | Ljubljana |
| `user.state` | State or province | |
| `user.country` | Country | Slovenia |
| `user.my.<key>` | A field the person fills in themselves in the Outlook add-in (defined by the Owner under **Organizations → Fields people fill in themselves**), e.g. `user.my.linkedin` | https://linkedin.com/in/… |
| `user.vcardUrl` | Public link to the person's contact card (.vcf), for an "Add to contacts" link | https://…/vcard/… |
| `user.ext.ext1` … `user.ext.ext15` | Extension attributes 1–15 | any text |

Extension attributes are the place for data that has no standard field — for example a second language title, a licence number or a direct-dial extension. Fill them in Entra ID / Active Directory (`extensionAttribute1…15`) and use `{{ user.ext.ext3 }}`.

Leading and trailing spaces are trimmed; empty strings become empty values.

## Organization data — `org.*`

Set in the portal under [Organizations](organizations.md) and inherited down the tree.

| Variable | Meaning |
|---|---|
| `org.name` | Company name |
| `org.address` | Address |
| `org.website` | Website (display text) |
| `org.websiteUrl` | Website (link) |
| `org.logoUrl` | Logo address (`https://…`) |
| `org.accentColor` | Accent colour, for example `#0f766e` |
| `org.phone` | Company phone |
| `org.phoneRegion` | Country of phone numbers (`SI`, `AT`, `DE` …), used by the `phone` filter |
| `org.linkedinUrl`, `org.facebookUrl`, `org.instagramUrl`, `org.youtubeUrl`, `org.xUrl` | Social profile links |
| `org.disclaimer` | Disclaimer (legal notice); use `{{ org.disclaimer \| escape \| newline_to_br }}` to keep line breaks |
| `org.<yourField>` | Any custom field you added |

## Conditions

Hide lines that would otherwise be empty:

```liquid
{% if user.mobilePhone %}
  M {{ user.mobilePhone }}<br>
{% endif %}
```

Other forms:

```liquid
{% if user.department == "Sales" %} … {% elsif user.department == "Support" %} … {% else %} … {% endif %}
{% unless user.jobTitle %} (no title) {% endunless %}
{% if user.jobTitle and user.department %} … {% endif %}
{% if user.mail contains "@example.com" %} … {% endif %}
```

## Assigning variables and defaults

```liquid
{% assign accent = org.accentColor | default: "#0f766e" %}
{% assign company = user.companyName | default: org.name %}
<span style="color:{{ accent }}">{{ company }}</span>
```

## Filters

Filters transform a value: `{{ value | filter: argument }}`. Commonly useful ones:

| Filter | Example | Result |
|---|---|---|
| `default` | `{{ user.jobTitle \| default: "Employee" }}` | fallback when empty |
| `remove` | `{{ user.mobilePhone \| remove: " " }}` | `+38641123456` (for `tel:` links) |
| `replace` | `{{ user.department \| replace: "&", "and" }}` | substitute text |
| `upcase`, `downcase`, `capitalize` | `{{ user.surname \| upcase }}` | `DOE` |
| `truncate` | `{{ user.jobTitle \| truncate: 40 }}` | shortened text |
| `append`, `prepend` | `{{ user.mail \| prepend: "mailto:" }}` | add text |
| `strip`, `size` | `{{ user.displayName \| size }}` | trim, length |

The standard Liquid filter set is available.

### Tidying up phone numbers — `phone`

Directories are rarely consistent: the same company has `040 333 444`, `+386 40 333 444`,
`00386 40 333 444` and `(040) 333-444` side by side, and a signature puts that on display. The
`phone` filter prints one agreed format without touching the directory.

| Example | Result |
|---|---|
| `{{ user.mobilePhone \| phone }}` | `+386 40 333 444` (international, the default) |
| `{{ user.mobilePhone \| phone: "national" }}` | `040 333 444` (brackets around the area code are kept only in the +1 plan, where they are the convention) |
| `{{ user.mobilePhone \| phone: "e164" }}` | `+38640333444`, for `href="tel:…"` |
| `{{ user.mobilePhone \| phone: "national", "AT" }}` | forces a country for this one value |

The country comes from **`org.phoneRegion`** (set it per organization in the portal; it is
inherited, so an Austrian subsidiary gets `+43` and the Slovenian parent `+386` from the same
template). A second argument overrides it.

Two rules worth knowing:

- **A value that cannot be read is printed unchanged.** "pokličite me", `int. 125`, a number too
  short to be real, or a national number with no country set: the filter never guesses a missing
  area code or country, because a wrong number in a signature is worse than an untidy one.
- **The directory is not modified.** Only the printed signature changes; SignetMail never writes
  back to Entra ID or AD.

For a `tel:` link, `phone: "e164"` is the correct form:

```liquid
<a href="tel:{{ user.mobilePhone | phone: "e164" }}">{{ user.mobilePhone | phone }}</a>
```

## What is not allowed

For security and stability SignetMail restricts templates:

- **No ranges** such as `(1..100)`; they are rejected when the template is saved. Loops over data (`{% for … %}`) are allowed, but total work is capped (step limit and nesting depth).
- **No access to .NET objects or server data** beyond `user.*` and `org.*`.
- **No scripts** in the output: `<script>`, event attributes (`onclick`…) and `javascript:` links are rejected on save/publish.
- Output is **always HTML-encoded**; there is no "raw" output.
- Templates that are too complex fail with a clear error instead of hanging the server.

## HTML for e-mail

Mail clients are not browsers. The most reliable rules:

1. **Tables for layout**, no `div` grids, no `flex`/`grid`.
2. **Inline styles** on every element (the CSS tab inlines for you).
3. **Images** with absolute `https://` URLs, `width`, `height`, `alt` and `style="display:block;border:0"`.
4. **Safe fonts**: Arial, Helvetica, Calibri, Verdana, Georgia, Times New Roman.
5. Links with `https://`, `mailto:` or `tel:` (use `| remove: " "` for phone numbers).
6. Keep the HTML small (under 60 KB).

## A complete example

```liquid
{%- assign accent = org.accentColor | default: "#0f766e" -%}
<table cellpadding="0" cellspacing="0" border="0" role="presentation"
       style="border-collapse:collapse;font-family:Arial,Helvetica,sans-serif;font-size:13px;line-height:18px;color:#1f2937;">
  <tr>
    {%- if org.logoUrl %}
    <td valign="top" style="padding:0 16px 0 0;">
      <img src="{{ org.logoUrl }}" width="80" height="80" alt="{{ org.name }}" style="display:block;border:0;">
    </td>
    {%- endif %}
    <td valign="top" style="padding-left:14px;border-left:3px solid {{ accent }};">
      <div style="font-size:15px;font-weight:bold;">{{ user.displayName }}</div>
      {%- if user.jobTitle %}<div>{{ user.jobTitle }}</div>{% endif %}
      {%- if user.businessPhone %}<div>T {{ user.businessPhone }}</div>{% endif %}
      {%- if user.mail %}<div><a href="mailto:{{ user.mail }}">{{ user.mail }}</a></div>{% endif %}
    </td>
  </tr>
</table>
```

## Plain-text parts

The text parts use the same variables and conditions but no HTML:

```liquid
{{ user.displayName }}
{%- if user.jobTitle %}
{{ user.jobTitle }}{% endif %}
{{ org.name }}
```

## Campaign banners

When a [campaign](campaigns.md) applies to a person, SignetMail appends the banner to the end of the rendered signature automatically (and its alternative text to the plain-text version). You do not add anything to the template for that.
