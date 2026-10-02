import type { MessageKey } from "../i18n";

export interface Snippet {
  id: string;
  label: MessageKey;
  html: string;
}

const TABLE = 'cellpadding="0" cellspacing="0" border="0"';

/** Pripravljeni kosi (tabele z inline slogi), ki delujejo v Outlooku. */
export const snippets: Snippet[] = [
  {
    id: "logoText",
    label: "snippet.logoText",
    html: `<table ${TABLE} style="font-family:Arial,sans-serif;font-size:13px;color:#1f2937"><tr><td style="padding-right:14px;vertical-align:top"><img src="{{ org.logoUrl }}" alt="{{ org.name }}" width="96" style="display:block;border:0"></td><td style="vertical-align:top"><b style="font-size:15px">{{ user.displayName }}</b><br>{{ user.jobTitle }}<br>{{ org.name }}</td></tr></table>`,
  },
  {
    id: "contacts",
    label: "snippet.contacts",
    html: `<table ${TABLE} style="font-family:Arial,sans-serif;font-size:13px;color:#1f2937"><tr><td>{% if user.businessPhone %}T {{ user.businessPhone }}<br>{% endif %}{% if user.mobilePhone %}M {{ user.mobilePhone }}<br>{% endif %}E <a href="mailto:{{ user.mail }}" style="color:#0f6cbd">{{ user.mail }}</a></td></tr></table>`,
  },
  {
    id: "divider",
    label: "snippet.divider",
    html: `<table ${TABLE} style="margin:8px 0"><tr><td width="200" style="border-top:1px solid #d1d5db;font-size:0;line-height:0;height:1px">&nbsp;</td></tr></table>`,
  },
  {
    id: "button",
    label: "snippet.button",
    html: `<table ${TABLE}><tr><td style="background:{{ org.accentColor }};border-radius:4px;padding:8px 16px"><a href="https://example.com" style="color:#ffffff;font-family:Arial,sans-serif;font-size:13px;text-decoration:none;font-weight:bold">Book a meeting</a></td></tr></table>`,
  },
  {
    id: "social",
    label: "snippet.social",
    html: `<table ${TABLE} style="font-family:Arial,sans-serif;font-size:12px"><tr><td><a href="https://www.linkedin.com/" style="color:#0f6cbd;text-decoration:none">LinkedIn</a> &nbsp;|&nbsp; <a href="https://www.facebook.com/" style="color:#0f6cbd;text-decoration:none">Facebook</a> &nbsp;|&nbsp; <a href="https://www.instagram.com/" style="color:#0f6cbd;text-decoration:none">Instagram</a></td></tr></table>`,
  },
  {
    id: "disclaimer",
    label: "snippet.disclaimer",
    html: `<table ${TABLE} style="margin-top:10px"><tr><td style="font-family:Arial,sans-serif;font-size:10px;line-height:14px;color:#6b7280">This message and any attachments are confidential and intended solely for the addressee. If you received it by mistake, please notify the sender and delete it.</td></tr></table>`,
  },
];
