/**
 * Oblikovalec podpisov: iz preprostega modela (postavitev, barva, pisava, logotip, polja …) ustvari vse štiri dele
 * predloge (Liquid). Model se shrani v Liquid komentar na vrhu predloge, zato se oblikovalec ob ponovnem odprtju
 * nastavi na isto stanje. Ustvarjen HTML upošteva pravila za Outlook: samo tabele, ves slog inline, brez border-radius.
 */
import type { TemplateContent } from "./types";

export type Layout = "classic" | "modern" | "compact" | "card";
export type LabelStyle = "letters" | "words" | "none";
export type SocialStyle = "none" | "badges" | "text";
export type FieldKey = "jobTitle" | "department" | "company" | "businessPhone" | "mobilePhone" | "mail" | "website" | "address";
export type FontKey = "arial" | "verdana" | "tahoma" | "trebuchet" | "segoe" | "georgia";

export interface DesignModel {
  v: 1;
  layout: Layout;
  accent: string;
  textColor: string;
  font: FontKey;
  size: number;
  /** "" = brez, "org" = logotip organizacije, sicer absoluten URL slike. */
  logo: string;
  logoWidth: number;
  show: Record<FieldKey, boolean>;
  labels: LabelStyle;
  social: SocialStyle;
  ctaText: string;
  ctaUrl: string;
  /** Absoluten URL pasice ("" = brez) in povezava ob kliku nanjo. */
  banner: string;
  bannerLink: string;
  disclaimer: boolean;
  /** Lasten HTML (lahko z Liquidom), dodan pod podpis — za napredne uporabnike. */
  customHtml: string;
  lang: "en" | "sl";
}

export const LAYOUTS: Layout[] = ["classic", "modern", "compact", "card"];
export const FIELD_KEYS: FieldKey[] = ["jobTitle", "department", "company", "businessPhone", "mobilePhone", "mail", "website", "address"];

export const FONTS: Record<FontKey, { label: string; stack: string }> = {
  arial: { label: "Arial", stack: "Arial,Helvetica,sans-serif" },
  verdana: { label: "Verdana", stack: "Verdana,Geneva,sans-serif" },
  tahoma: { label: "Tahoma", stack: "Tahoma,Verdana,sans-serif" },
  trebuchet: { label: "Trebuchet MS", stack: "'Trebuchet MS',Arial,sans-serif" },
  segoe: { label: "Segoe UI", stack: "'Segoe UI',Arial,sans-serif" },
  georgia: { label: "Georgia", stack: "Georgia,'Times New Roman',serif" },
};

export const SWATCHES = ["#0f766e", "#0f6cbd", "#1e3a8a", "#7c3aed", "#b0263a", "#c2410c", "#15803d", "#111827"];

const SOCIAL: { key: string; badge: string; name: string }[] = [
  { key: "linkedinUrl", badge: "in", name: "LinkedIn" },
  { key: "facebookUrl", badge: "f", name: "Facebook" },
  { key: "instagramUrl", badge: "ig", name: "Instagram" },
  { key: "youtubeUrl", badge: "&#9654;", name: "YouTube" },
  { key: "xUrl", badge: "X", name: "X" },
];

const LABELS: Record<"en" | "sl", Record<"businessPhone" | "mobilePhone" | "mail", string>> = {
  en: { businessPhone: "Phone", mobilePhone: "Mobile", mail: "Email" },
  sl: { businessPhone: "Tel.", mobilePhone: "Mob.", mail: "E-pošta" },
};
const LETTERS = { businessPhone: "T", mobilePhone: "M", mail: "E" };

export function defaultDesign(org: Record<string, string>, lang: "en" | "sl", layout: Layout = "classic"): DesignModel {
  return {
    v: 1,
    layout,
    accent: safeColor(org.accentColor, "#0f766e"),
    textColor: "#1f2937",
    font: "arial",
    size: 13,
    logo: org.logoUrl ? "org" : "",
    logoWidth: 80,
    show: { jobTitle: true, department: false, company: true, businessPhone: true, mobilePhone: true, mail: true, website: true, address: false },
    labels: "letters",
    social: SOCIAL.some((s) => org[s.key]) ? "badges" : "none",
    ctaText: "",
    ctaUrl: "",
    banner: "",
    bannerLink: "",
    disclaimer: !!org.disclaimer,
    customHtml: "",
    lang,
  };
}

function safeColor(value: string | undefined, fallback: string): string {
  return value && /^#[0-9a-f]{3}([0-9a-f]{3})?$/i.test(value.trim()) ? value.trim() : fallback;
}

function esc(value: string): string {
  return value.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/\{/g, "&#123;").replace(/\}/g, "&#125;");
}

function safeUrl(value: string): string {
  const url = value.trim();
  return /^(https:\/\/|http:\/\/|mailto:|tel:)/i.test(url) ? esc(url) : "";
}

// ---------- shranjevanje modela v predlogi ----------

const MARKER = /^\s*\{%-?\s*comment\s*-?%\}\s*signetmail-design:([A-Za-z0-9+/=]+)\s*\{%-?\s*endcomment\s*-?%\}\s*/;

function encode(text: string): string {
  const bytes = new TextEncoder().encode(text);
  let binary = "";
  bytes.forEach((b) => (binary += String.fromCharCode(b)));
  return btoa(binary);
}

function decode(text: string): string {
  return new TextDecoder().decode(Uint8Array.from(atob(text), (c) => c.charCodeAt(0)));
}

/** Odstrani oznako oblikovalca: podpis postane navadna predloga za prosto urejanje. */
export function detachDesign(newHtml: string): string {
  return newHtml.replace(MARKER, "");
}

/** Prebere model iz predloge; null, če predloge ni ustvaril oblikovalec. */
export function parseDesign(newHtml: string): DesignModel | null {
  const match = MARKER.exec(newHtml);
  if (!match) return null;
  try {
    const raw = JSON.parse(decode(match[1])) as Partial<DesignModel>;
    if (raw.v !== 1) return null;
    const base = defaultDesign({}, raw.lang === "sl" ? "sl" : "en");
    return { ...base, ...raw, show: { ...base.show, ...(raw.show ?? {}) } } as DesignModel;
  } catch {
    return null;
  }
}

// ---------- ustvarjanje predloge ----------

interface Ctx {
  m: DesignModel;
  font: string;
  accent: string;
  text: string;
  muted: string;
  size: number;
  line: number;
}

const TABLE = 'cellpadding="0" cellspacing="0" border="0" role="presentation"';

function ctx(m: DesignModel): Ctx {
  return {
    m,
    font: FONTS[m.font]?.stack ?? FONTS.arial.stack,
    accent: safeColor(m.accent, "#0f766e"),
    text: safeColor(m.textColor, "#1f2937"),
    muted: "#6b7280",
    size: Math.min(16, Math.max(11, Math.round(m.size))),
    line: Math.round(Math.min(16, Math.max(11, m.size)) * 1.4),
  };
}

function logoImg(c: Ctx, width: number): string {
  const src = c.m.logo === "org" ? "{{ org.logoUrl }}" : safeUrl(c.m.logo);
  if (!src) return "";
  const w = Math.min(200, Math.max(24, Math.round(width)));
  return `<img src="${src}" width="${w}" alt="{{ org.name }}" style="display:block;border:0;width:${w}px;height:auto;">`;
}

function ifLogo(c: Ctx, inner: string): string {
  if (!inner) return "";
  return c.m.logo === "org" ? `{%- if org.logoUrl %}${inner}{%- endif %}` : inner;
}

function label(c: Ctx, key: "businessPhone" | "mobilePhone" | "mail"): string {
  if (c.m.labels === "none") return "";
  const text = c.m.labels === "letters" ? LETTERS[key] : LABELS[c.m.lang][key];
  return `<span style="color:${c.accent};font-weight:bold;">${esc(text)}</span>&nbsp;`;
}

function contact(c: Ctx, key: "businessPhone" | "mobilePhone" | "mail"): string {
  const value = `{{ user.${key} }}`;
  const href = key === "mail" ? `mailto:{{ user.mail }}` : `tel:{{ user.${key} | remove: ' ' }}`;
  return `${label(c, key)}<a href="${href}" style="color:${c.text};text-decoration:none;">${value}</a>`;
}

const CONTACTS = ["businessPhone", "mobilePhone", "mail"] as const;

/** Kontakti vsak v svoji vrstici. */
function contactLines(c: Ctx): string {
  return CONTACTS.filter((k) => c.m.show[k])
    .map((k) => `{%- if user.${k} %}\n<div>${contact(c, k)}</div>{%- endif %}`)
    .join("\n");
}

/** Kontakti v eni vrstici (ločeni s presledki, ker ne vemo, kateri obstajajo). */
function contactInline(c: Ctx): string {
  return CONTACTS.filter((k) => c.m.show[k])
    .map((k) => `{%- if user.${k} %}<span style="white-space:nowrap;">${contact(c, k)}</span>&nbsp;&nbsp;&nbsp; {% endif %}`)
    .join("");
}

const COMPANY = "{{ user.companyName | default: org.name }}";

function companyBlock(c: Ctx, inline = false): string {
  const parts: string[] = [];
  if (c.m.show.company) parts.push(`{%- if user.companyName or org.name %}<span style="font-weight:bold;color:${c.accent};">${COMPANY}</span>{%- endif %}`);
  if (c.m.show.address) parts.push(`{%- if org.address %}<span style="color:${c.muted};">{{ org.address }}</span>{%- endif %}`);
  if (c.m.show.website) parts.push(`{%- if org.website %}<a href="{{ org.websiteUrl | default: org.website }}" style="color:${c.accent};text-decoration:none;">{{ org.website }}</a>{%- endif %}`);
  if (!parts.length) return "";
  return inline ? parts.join(`&nbsp;&nbsp;&nbsp; `) : parts.map((p) => `<div>${p}</div>`).join("\n");
}

function nameBlock(c: Ctx, color = "#111827"): string {
  return `<div style="font-size:${c.size + 3}px;line-height:${c.line + 4}px;font-weight:bold;color:${color};">{{ user.displayName }}</div>`;
}

function titleBlock(c: Ctx, titleColor = "#4b5563"): string {
  const out: string[] = [];
  if (c.m.show.jobTitle) out.push(`{%- if user.jobTitle %}\n<div style="color:${titleColor};">{{ user.jobTitle }}</div>{%- endif %}`);
  if (c.m.show.department) out.push(`{%- if user.department %}\n<div style="color:${c.muted};">{{ user.department }}</div>{%- endif %}`);
  return out.join("\n");
}

function social(c: Ctx): string {
  if (c.m.social === "none") return "";
  const any = SOCIAL.map((s) => `org.${s.key}`).join(" or ");
  if (c.m.social === "text") {
    const links = SOCIAL.map(
      (s) => `{%- if org.${s.key} %}<a href="{{ org.${s.key} }}" style="color:${c.accent};text-decoration:none;">${s.name}</a>&nbsp;&nbsp; {% endif %}`,
    ).join("");
    return `{%- if ${any} %}\n<tr><td style="padding-top:10px;font-size:${c.size - 1}px;">${links}</td></tr>{%- endif %}`;
  }
  const cells = SOCIAL.map(
    (s) =>
      `{%- if org.${s.key} %}<td width="22" height="22" align="center" valign="middle" bgcolor="${c.accent}" style="background:${c.accent};width:22px;height:22px;font-family:Arial,sans-serif;font-size:11px;line-height:22px;font-weight:bold;"><a href="{{ org.${s.key} }}" title="${s.name}" style="color:#ffffff;text-decoration:none;display:block;">${s.badge}</a></td><td width="5" style="font-size:0;line-height:0;">&nbsp;</td>{%- endif %}`,
  ).join("");
  return `{%- if ${any} %}\n<tr><td style="padding-top:10px;"><table ${TABLE}><tr>${cells}</tr></table></td></tr>{%- endif %}`;
}

function extras(c: Ctx): string {
  const rows: string[] = [];
  rows.push(social(c));
  const ctaUrl = safeUrl(c.m.ctaUrl);
  if (c.m.ctaText.trim() && ctaUrl) {
    rows.push(
      `<tr><td style="padding-top:12px;"><table ${TABLE}><tr><td bgcolor="${c.accent}" style="background:${c.accent};padding:7px 16px;"><a href="${ctaUrl}" style="color:#ffffff;text-decoration:none;font-weight:bold;font-size:${c.size - 1}px;">${esc(c.m.ctaText.trim())}</a></td></tr></table></td></tr>`,
    );
  }
  const banner = safeUrl(c.m.banner);
  if (banner) {
    const img = `<img src="${banner}" width="420" alt="" style="display:block;border:0;width:420px;max-width:100%;height:auto;">`;
    const link = safeUrl(c.m.bannerLink);
    rows.push(`<tr><td style="padding-top:12px;">${link ? `<a href="${link}">${img}</a>` : img}</td></tr>`);
  }
  if (c.m.customHtml.trim()) rows.push(`<tr><td style="padding-top:12px;">${c.m.customHtml.trim()}</td></tr>`);
  if (c.m.disclaimer) {
    rows.push(
      `{%- if org.disclaimer %}\n<tr><td style="padding-top:12px;font-size:10px;line-height:14px;color:#8a94a3;">{{ org.disclaimer | escape | newline_to_br }}</td></tr>{%- endif %}`,
    );
  }
  return rows.filter(Boolean).join("\n");
}

function wrap(c: Ctx, main: string): string {
  const style = `border-collapse:collapse;font-family:${c.font};font-size:${c.size}px;line-height:${c.line}px;color:${c.text};`;
  return `<table ${TABLE} style="${style}">\n<tr><td>\n${main}\n</td></tr>\n${extras(c)}\n</table>`;
}

function classic(c: Ctx): string {
  const logo = ifLogo(c, logoImg(c, c.m.logoWidth) && `\n<td valign="top" style="padding:0 16px 0 0;">${logoImg(c, c.m.logoWidth)}</td>`);
  const contacts = contactLines(c);
  const company = companyBlock(c);
  return wrap(
    c,
    `<table ${TABLE}><tr>${logo}
<td valign="top" style="padding:0 0 0 14px;border-left:3px solid ${c.accent};">
${nameBlock(c)}
${titleBlock(c)}
${contacts ? `<div style="padding-top:8px;">\n${contacts}\n</div>` : ""}
${company ? `<div style="padding-top:8px;">\n${company}\n</div>` : ""}
</td></tr></table>`,
  );
}

function modern(c: Ctx): string {
  const contacts = contactInline(c);
  const company = companyBlock(c, true);
  const logo = ifLogo(c, logoImg(c, c.m.logoWidth) && `<div style="padding-top:10px;">${logoImg(c, c.m.logoWidth)}</div>`);
  return wrap(
    c,
    `${nameBlock(c)}
${titleBlock(c, c.accent)}
<table ${TABLE} width="320" style="width:320px;"><tr><td height="10" style="border-bottom:2px solid ${c.accent};font-size:0;line-height:0;height:10px;">&nbsp;</td></tr></table>
${contacts ? `<div style="padding-top:8px;">${contacts}</div>` : ""}
${company ? `<div style="padding-top:4px;">${company}</div>` : ""}
${logo}`,
  );
}

function compact(c: Ctx): string {
  const width = Math.min(c.m.logoWidth, 56);
  const logo = ifLogo(c, logoImg(c, width) && `<td valign="middle" style="padding:0 12px 0 0;">${logoImg(c, width)}</td>`);
  const title = c.m.show.jobTitle ? `{%- if user.jobTitle %} <span style="color:#c0c4cc;">|</span> {{ user.jobTitle }}{%- endif %}` : "";
  const company = c.m.show.company
    ? `{%- if user.companyName or org.name %} <span style="color:#c0c4cc;">|</span> <span style="color:${c.accent};font-weight:bold;">${COMPANY}</span>{%- endif %}`
    : "";
  const contacts = contactInline(c);
  const site = c.m.show.website ? `{%- if org.website %}<a href="{{ org.websiteUrl | default: org.website }}" style="color:${c.accent};text-decoration:none;">{{ org.website }}</a>{%- endif %}` : "";
  return wrap(
    c,
    `<table ${TABLE}><tr>${logo}
<td valign="middle">
<div><b style="color:#111827;">{{ user.displayName }}</b>${title}${company}</div>
${contacts || site ? `<div style="font-size:${c.size - 1}px;">${contacts}${site}</div>` : ""}
</td></tr></table>`,
  );
}

function card(c: Ctx): string {
  const logo = ifLogo(c, logoImg(c, c.m.logoWidth) && `<div style="padding-bottom:10px;">${logoImg(c, c.m.logoWidth)}</div>`);
  const contacts = contactLines(c);
  const company = companyBlock(c);
  return wrap(
    c,
    `<table ${TABLE} width="380" style="width:380px;"><tr><td bgcolor="#f6f7f9" style="background:#f6f7f9;border-top:4px solid ${c.accent};padding:14px 18px;">
${logo}
${nameBlock(c, c.accent)}
${titleBlock(c)}
${contacts ? `<div style="padding-top:8px;">\n${contacts}\n</div>` : ""}
${company ? `<div style="padding-top:8px;">\n${company}\n</div>` : ""}
</td></tr></table>`,
  );
}

function reply(c: Ctx): string {
  const title = c.m.show.jobTitle ? `{%- if user.jobTitle %} · <span style="color:#4b5563;">{{ user.jobTitle }}</span>{%- endif %}` : "";
  const company = c.m.show.company ? `{%- if user.companyName or org.name %}<span style="color:${c.accent};font-weight:bold;">${COMPANY}</span>&nbsp;&nbsp;&nbsp; {% endif %}` : "";
  const style = `border-collapse:collapse;font-family:${c.font};font-size:${c.size - 1}px;line-height:${c.line - 1}px;color:${c.text};`;
  return `<table ${TABLE} style="${style}"><tr><td style="padding-left:10px;border-left:2px solid ${c.accent};">
<div><b style="color:#111827;">{{ user.displayName }}</b>${title}</div>
<div>${company}${contactInline(c)}</div>
</td></tr></table>`;
}

function textVersion(m: DesignModel, short: boolean): string {
  const lines: string[] = ["{{ user.displayName }}"];
  const opt = (cond: string, value: string) => `{% if ${cond} %}\n${value}{% endif %}`;
  if (m.show.jobTitle) lines.push(opt("user.jobTitle", "{{ user.jobTitle }}"));
  if (!short && m.show.department) lines.push(opt("user.department", "{{ user.department }}"));
  if (m.show.company) lines.push(opt("user.companyName or org.name", COMPANY));
  for (const key of CONTACTS) {
    if (!m.show[key]) continue;
    const prefix = m.labels === "none" ? "" : `${m.labels === "letters" ? LETTERS[key] : LABELS[m.lang][key]} `;
    lines.push(opt(`user.${key}`, `${prefix}{{ user.${key} }}`));
  }
  if (!short && m.show.website) lines.push(opt("org.website", "{{ org.website }}"));
  if (!short && m.show.address) lines.push(opt("org.address", "{{ org.address }}"));
  return lines.join("");
}

const BUILDERS: Record<Layout, (c: Ctx) => string> = { classic, modern, compact, card };

/** Vsi štirje deli predloge iz modela (model je shranjen v komentarju na vrhu newHtml). */
export function generateDesign(model: DesignModel): TemplateContent {
  const c = ctx(model);
  const marker = `{%- comment -%}signetmail-design:${encode(JSON.stringify(model))}{%- endcomment -%}\n`;
  return {
    newHtml: marker + BUILDERS[model.layout](c),
    newText: textVersion(model, false),
    replyHtml: reply(c),
    replyText: textVersion(model, true),
  };
}

// ---------- lokalni prikaz (sličice postavitev) ----------

/** Polja, katerih vrednosti oblikovalec potrebuje za sličice. */
export const SAMPLE_PATHS = [
  "user.displayName",
  "user.jobTitle",
  "user.department",
  "user.companyName",
  "user.businessPhone",
  "user.mobilePhone",
  "user.mail",
  "org.name",
  "org.address",
  "org.website",
  "org.websiteUrl",
  "org.logoUrl",
  "org.accentColor",
  "org.disclaimer",
  ...SOCIAL.map((s) => `org.${s.key}`),
];

const htmlEscape = (value: string) => value.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

/**
 * Zelo preprost izris Liquida, ki ga ustvari oblikovalec (if/or, default, remove, escape, newline_to_br),
 * z danimi vrednostmi. Namenjen samo sličicam; pravi predogled vedno izriše strežnik.
 */
export function renderSample(liquid: string, values: Record<string, string>): string {
  const get = (path: string) => values[path.trim()] ?? "";
  let out = liquid.replace(/\{%-?\s*comment\s*-?%\}[\s\S]*?\{%-?\s*endcomment\s*-?%\}/g, "");
  const ifBlock = /\{%-?\s*if\s+([^%]+?)\s*-?%\}((?:(?!\{%-?\s*if\b)[\s\S])*?)\{%-?\s*endif\s*-?%\}/;
  for (let guard = 0; guard < 500 && ifBlock.test(out); guard++) {
    out = out.replace(ifBlock, (_, cond: string, inner: string) => (cond.split(/\s+or\s+/).some((p) => get(p)) ? inner : ""));
  }
  return out.replace(/\{\{-?\s*([\s\S]*?)\s*-?\}\}/g, (_, expr: string) => {
    const [base, ...filters] = expr.split("|").map((s) => s.trim());
    let value = get(base);
    let raw = false;
    for (const filter of filters) {
      const [name, arg = ""] = filter.split(":").map((s) => s.trim());
      if (name === "default" && !value) value = /^["']/.test(arg) ? arg.slice(1, -1) : get(arg);
      if (name === "remove") value = value.split(arg.replace(/^["']|["']$/g, "")).join("");
      if (name === "newline_to_br") {
        value = htmlEscape(value).replace(/\r?\n/g, "<br>");
        raw = true;
      }
    }
    return raw ? value : htmlEscape(value);
  });
}
