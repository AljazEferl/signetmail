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

export function toEditable(html: string): string {
  // 1. {% … %} → komentar
  let result = html.replace(/\{%-?[\s\S]*?-?%\}/g, (tag) => `<!--lq:${encode(tag)}-->`);
  // 2. {{ … }} v besedilu (ne v oznakah in komentarjih) → čip
  result = result.replace(/(<!--[\s\S]*?-->|<[^>]*>)|(\{\{[\s\S]*?\}\})/g, (_match, markup: string | undefined, expression: string | undefined) => {
    if (markup !== undefined) return markup;
    const label = expression!.replace(/^\{\{-?\s*|\s*-?\}\}$/g, "");
    return `<span class="sm-field" contenteditable="false" data-lq="${encode(expression!)}">${escapeText(label)}</span>`;
  });
  // 3. slike z Liquid naslovom → nadomestna slika
  result = result.replace(/<img\b[^>]*>/gi, (img) =>
    img.replace(/\ssrc\s*=\s*("([^"]*\{\{[^"]*)"|'([^']*\{\{[^']*)')/i, (_, __, doubleQuoted: string | undefined, singleQuoted: string | undefined) =>
      ` src="${PLACEHOLDER_IMAGE}" data-lq-src="${encode(doubleQuoted ?? singleQuoted ?? "")}"`,
    ),
  );
  return result;
}

export function fromEditable(html: string): string {
  const doc = new DOMParser().parseFromString(`<body>${html}</body>`, "text/html");
  const sentinel = (raw: string) => doc.createTextNode(`${OPEN}${encode(raw)}${CLOSE}`);

  doc.body.querySelectorAll("span[data-lq]").forEach((el) => el.replaceWith(sentinel(decode(el.getAttribute("data-lq") ?? ""))));
  doc.body.querySelectorAll("img[data-lq-src]").forEach((img) => {
    img.setAttribute("src", decode(img.getAttribute("data-lq-src") ?? ""));
    img.removeAttribute("data-lq-src");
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
