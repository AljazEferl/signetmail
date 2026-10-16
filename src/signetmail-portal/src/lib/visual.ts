/**
 * Pretvorba med Liquid predlogo in vsebino za vizualni urejevalnik (contentEditable).
 *
 * - {{ polje }} v besedilu postane nespremenljiv "čip",
 * - {% pogoj %} / {% endif %} postane HTML komentar (ostane na istem mestu, tudi med vrsticami tabele),
 * - src="{{ org.logoUrl }}" dobi nadomestno sliko, izvirni zapis pa se hrani v data-lq-src.
 * Pri shranjevanju se vse vrne v Liquid. Predloge z Liquidom znotraj HTML oznak vizualno ne urejamo.
 */

const OPEN = "";
const CLOSE = "";
const PLACEHOLDER_IMAGE =
  "data:image/svg+xml;utf8," +
  encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" width="96" height="48"><rect width="96" height="48" fill="#e5e7eb"/><text x="48" y="28" font-family="Arial" font-size="12" text-anchor="middle" fill="#6b7280">logo</text></svg>',
  );

function encode(raw: string): string {
  const bytes = new TextEncoder().encode(raw);
  let binary = "";
  bytes.forEach((b) => (binary += String.fromCharCode(b)));
  return btoa(binary);
}

function decode(encoded: string): string {
  const binary = atob(encoded);
  const bytes = Uint8Array.from(binary, (c) => c.charCodeAt(0));
  return new TextDecoder().decode(bytes);
}

function escapeText(value: string): string {
  return value.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
}

export interface VisualCheck {
  ok: boolean;
}

/** Vizualno urejanje je varno le, če Liquid ni znotraj HTML oznak ({% %} nikjer, {{ }} samo v vrednosti atributa). */
export function canEditVisually(html: string): VisualCheck {
  for (const tag of html.match(/<[a-zA-Z][^>]*>/g) ?? []) {
    if (/\{%/.test(tag)) return { ok: false };
    const withoutValues = tag.replace(/"[^"]*"|'[^']*'/g, '""');
    if (/\{\{/.test(withoutValues)) return { ok: false };
  }
  return { ok: true };
}

const LIQUID_COMMENT = /\{%-?\s*comment\s*-?%\}[\s\S]*?\{%-?\s*endcomment\s*-?%\}/g;
const ATTR_PREFIX = "data-lq-attr-";

export function toEditable(html: string): string {
  // 0. {% comment %} … {% endcomment %} → en sam komentar (vsebina se ne sme prikazati kot besedilo)
  let result = html.replace(LIQUID_COMMENT, (block) => `<!--lq:${encode(block)}-->`);
  // 1. {% … %} → komentar
  result = result.replace(/\{%-?[\s\S]*?-?%\}/g, (tag) => `<!--lq:${encode(tag)}-->`);
  // 2. {{ … }} v besedilu (ne v oznakah in komentarjih) → čip
  result = result.replace(/(<!--[\s\S]*?-->|<[^>]*>)|(\{\{[\s\S]*?\}\})/g, (_match, markup: string | undefined, expression: string | undefined) => {
    if (markup !== undefined) return markup;
    const label = expression!.replace(/^\{\{-?\s*|\s*-?\}\}$/g, "");
    return `<span class="sm-field sm-empty" contenteditable="false" data-lq="${encode(expression!)}" title="${escapeText(label)}">${escapeText(label)}</span>`;
  });
  // 3. atributi z Liquidom (src, href, style …) → prikazna vrednost, izvirnik v data-lq-attr-*
  result = result.replace(/<[a-zA-Z][^>]*>/g, (tag) =>
    tag.replace(/\s([a-zA-Z][\w:-]*)\s*=\s*("([^"]*\{\{[^"]*)"|'([^']*\{\{[^']*)')/g, (_m, name: string, _q, doubleQuoted: string | undefined, singleQuoted: string | undefined) => {
      const original = doubleQuoted ?? singleQuoted ?? "";
      const lower = name.toLowerCase();
      const shown = lower === "src" ? PLACEHOLDER_IMAGE : original.replace(/\{\{[\s\S]*?\}\}/g, "").replace(/"/g, "&quot;");
      return ` ${name}="${shown}" ${ATTR_PREFIX}${lower}="${encode(original)}"`;
    }),
  );
  return result;
}

/**
 * Čipom in atributom v urejevalniku nastavi prave vrednosti izbranega uporabnika (npr. ime namesto user.displayName,
 * barvo namesto {{ accent }}). Kode to ne spremeni: ob shranjevanju se vrne izvirni Liquid.
 */
export function applyValues(doc: Document, values: Record<string, string>): void {
  const valueOf = (expression: string) => values[expression.replace(/^\{\{-?\s*|\s*-?\}\}$/g, "")];
  doc.querySelectorAll<HTMLElement>("span.sm-field[data-lq]").forEach((chip) => {
    const raw = decode(chip.getAttribute("data-lq") ?? "");
    const label = raw.replace(/^\{\{-?\s*|\s*-?\}\}$/g, "");
    const value = valueOf(raw);
    const filled = value !== undefined && value.trim() !== "";
    chip.textContent = filled ? value : label;
    chip.classList.toggle("sm-empty", !filled);
    chip.title = label;
  });
  doc.body.querySelectorAll("*").forEach((el) => {
    for (const attr of Array.from(el.attributes)) {
      if (!attr.name.startsWith(ATTR_PREFIX)) continue;
      const name = attr.name.slice(ATTR_PREFIX.length);
      const original = decode(attr.value);
      let missing = false;
      const resolved = original.replace(/\{\{[\s\S]*?\}\}/g, (tag) => {
        const value = valueOf(tag);
        if (value === undefined || value === "") missing = true;
        return value ?? "";
      });
      el.setAttribute(name, name === "src" && (missing || !resolved.trim()) ? PLACEHOLDER_IMAGE : resolved);
    }
  });
}

export function fromEditable(html: string): string {
  const doc = new DOMParser().parseFromString(`<body>${html}</body>`, "text/html");
  const sentinel = (raw: string) => doc.createTextNode(`${OPEN}${encode(raw)}${CLOSE}`);

  doc.body.querySelectorAll("span[data-lq]").forEach((el) => el.replaceWith(sentinel(decode(el.getAttribute("data-lq") ?? ""))));
  doc.body.querySelectorAll("*").forEach((el) => {
    for (const attr of Array.from(el.attributes)) {
      if (!attr.name.startsWith(ATTR_PREFIX)) continue;
      el.setAttribute(attr.name.slice(ATTR_PREFIX.length), `${OPEN}${encode(decode(attr.value))}${CLOSE}`);
      el.removeAttribute(attr.name);
    }
  });
  doc.body.querySelectorAll("[contenteditable]").forEach((el) => el.removeAttribute("contenteditable"));

  const walker = doc.createTreeWalker(doc.body, NodeFilter.SHOW_COMMENT);
  const comments: Comment[] = [];
  while (walker.nextNode()) comments.push(walker.currentNode as Comment);
  comments.forEach((comment) => {
    if (comment.data.startsWith("lq:")) comment.replaceWith(sentinel(decode(comment.data.slice(3))));
  });

  return doc.body.innerHTML.replace(new RegExp(`${OPEN}([A-Za-z0-9+/=]+)${CLOSE}`, "g"), (_, encoded: string) => decode(encoded));
}
