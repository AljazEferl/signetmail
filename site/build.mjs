// Zgradi predstavitveno stran za strežnik: node site/build.mjs [izhod/index.html]
//
// Iz ene datoteke (site/index.html, slovensko besedilo + angleški slovar v <script>) nastaneta dve statični strani:
//   /          slovensko    (index.html)
//   /en/       angleško     (en/index.html)
// Vsaka ima svoj <title>, opis, canonical, hreflang, Open Graph in strukturirane podatke (JSON-LD).
// Prevod se vstavi ob gradnji, ne v brskalniku, da iskalniki in družabna omrežja vidijo pravo besedilo.
// Poleg tega se kopira site/static/ (pisave, favicon, og.png, robots.txt) in nastane sitemap.xml.
import { readFileSync, writeFileSync, mkdirSync, cpSync, existsSync } from "node:fs";
import { createHash } from "node:crypto";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const out = resolve(process.argv[2] ?? resolve(here, "../deploy/cloud/site/index.html"));
const outDir = dirname(out);
const ORIGIN = "https://signetmail.si";
const cfg = JSON.parse(readFileSync(resolve(here, "config.json"), "utf8"));
const source = readFileSync(resolve(here, "index.html"), "utf8");

const split = source.indexOf('<div class="wrap">');
if (split < 0) throw new Error('site/index.html nima <div class="wrap">');
const headPart = source.slice(0, split);
let bodyPart = source.slice(split);

// ---------- slovar: EN iz <script>, SL iz besedila v HTML ----------
const dictStart = bodyPart.indexOf("var dict = {");
const dictEnd = bodyPart.indexOf('var lang = "sl";');
if (dictStart < 0 || dictEnd < 0) throw new Error("V site/index.html ni slovarja (var dict = {...}).");
const dict = new Function(`${bodyPart.slice(dictStart, dictEnd)}; return dict;`)();
bodyPart = bodyPart.replace(/<script>[\s\S]*<\/script>/, "").trimEnd();

const ELEMENT = /<([a-zA-Z][\w-]*)((?:[^>"]|"[^"]*")*?)\bdata-i="([^"]+)"((?:[^>"]|"[^"]*")*)>([\s\S]*?)<\/\1>/g;
const sl = {};
for (const m of bodyPart.matchAll(ELEMENT)) sl[m[3]] = decode(m[5]);
dict.sl = sl;

function decode(text) {
  return text.replace(/&amp;/g, "&").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'");
}
function esc(text) {
  return text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
}
function attr(text) {
  return esc(text).replace(/"/g, "&quot;");
}

// ---------- vsebina po jezikih ----------
const meta = {
  sl: {
    lang: "sl",
    path: "/",
    locale: "sl_SI",
    title: "SignetMail: e-poštni podpisi za Microsoft 365 in Google Workspace",
    description:
      "Centralno upravljanje e-poštnih podpisov za Outlook in Gmail. Podatki iz imenika, pravila, kampanje s pasico, možna lastna namestitev. Brezplačno za manjša podjetja, lastna namestitev.",
    ogAlt: "SignetMail: enotni e-poštni podpisi iz imenika",
    copied: "Kopirano",
    aria: {},
  },
  en: {
    lang: "en",
    path: "/en/",
    locale: "en_US",
    title: "SignetMail: e-mail signatures for Microsoft 365 and Google Workspace",
    description:
      "Central e-mail signature management for Outlook and Gmail. Directory data, rules, banner campaigns, optional self-hosting. Free for smaller companies, self-hosted.",
    ogAlt: "SignetMail: consistent e-mail signatures from your directory",
    copied: "Copied",
    aria: {
      "Glavna navigacija": "Main navigation",
      "Jezik / Language": "Language",
      "Primerjava: neenotni podpisi danes in enoten podpis s SignetMail": "Comparison: inconsistent signatures today and one consistent signature with SignetMail",
      "Prikaz: sprememba naziva v imeniku posodobi podpis": "Demo: changing a title in the directory updates the signature",
      "Težave, ki jih rešuje": "Problems it solves",
      "Imenik gre v SignetMail, ta pa podpis dostavi v Outlook in Gmail": "The directory feeds SignetMail, which delivers the signature to Outlook and Gmail",
      "Primer predloge v Liquidu": "Example of a Liquid template",
      Noga: "Footer",
    },
  },
};

const faqKeys = [1, 2, 3, 4, 5, 6, 7, 8, 9];

function structuredData(lang) {
  const m = meta[lang];
  const d = dict[lang];
  return {
    "@context": "https://schema.org",
    "@graph": [
      {
        "@type": "Organization",
        "@id": `${ORIGIN}/#organization`,
        name: "SignetMail",
        url: `${ORIGIN}/`,
        logo: `${ORIGIN}/favicon.svg`,
        email: "info@signetmail.si",
      },
      {
        "@type": "WebSite",
        "@id": `${ORIGIN}/#website`,
        url: `${ORIGIN}/`,
        name: "SignetMail",
        publisher: { "@id": `${ORIGIN}/#organization` },
        inLanguage: ["sl", "en"],
      },
      {
        "@type": "SoftwareApplication",
        "@id": `${ORIGIN}${m.path}#software`,
        name: "SignetMail",
        url: `${ORIGIN}${m.path}`,
        description: m.description,
        applicationCategory: "BusinessApplication",
        operatingSystem: "Web, Windows",
        inLanguage: m.lang,
        publisher: { "@id": `${ORIGIN}/#organization` },
        offers: [
          { "@type": "Offer", name: "Community", price: "0", priceCurrency: "EUR", description: m.lang === "sl" ? "Brezplačno za manjša podjetja" : "Free for smaller companies" },
        ],
      },
      {
        "@type": "FAQPage",
        "@id": `${ORIGIN}${m.path}#faq`,
        inLanguage: m.lang,
        mainEntity: faqKeys.map((n) => ({
          "@type": "Question",
          name: d[`q${n}`],
          acceptedAnswer: { "@type": "Answer", text: d[`a${n}`] },
        })),
      },
    ],
  };
}

// ---------- pisave (samogostiteljske: brez povezave z Google, hitreje, skladno z GDPR) ----------
const LATIN = "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD";
const LATIN_EXT = "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF";
const faces = [];
for (const [family, file, weights] of [
  ["Hanken Grotesk", "hanken-grotesk", [400, 500, 600, 700]],
  ["Young Serif", "young-serif", [400]],
  ["JetBrains Mono", "jetbrains-mono", [400, 500]],
]) {
  for (const weight of weights) {
    for (const [subset, range] of [["latin-ext", LATIN_EXT], ["latin", LATIN]]) {
      faces.push(
        `@font-face{font-family:"${family}";font-style:normal;font-display:swap;font-weight:${weight};src:url(/fonts/${file}-${subset}-${weight}-normal.woff2) format("woff2");unicode-range:${range}}`,
      );
    }
  }
}

// Stara vira (Google Fonts) iz izvorne datoteke se odstrani; namesto nje pridejo lokalne pisave.
const styleHead = headPart
  .replace(/<title>[\s\S]*?<\/title>/, "")
  .replace(/<meta name="description"[^>]*>/, "")
  .replace(/<link rel="preconnect"[^>]*>\s*/g, "")
  .replace(/<link rel="stylesheet" href="https:\/\/fonts\.googleapis\.com[^>]*>\s*/, "")
  .trim();

function headFor(lang) {
  const m = meta[lang];
  const other = lang === "sl" ? "en" : "sl";
  const url = `${ORIGIN}${m.path}`;
  const image = `${ORIGIN}/og.png`;
  return `<title>${esc(m.title)}</title>
<meta name="description" content="${attr(m.description)}">
<meta name="robots" content="index,follow,max-image-preview:large">
<meta name="theme-color" content="#0b1624" media="(prefers-color-scheme: light)">
<meta name="theme-color" content="#050c14" media="(prefers-color-scheme: dark)">
<link rel="canonical" href="${url}">
<link rel="alternate" hreflang="sl" href="${ORIGIN}/">
<link rel="alternate" hreflang="en" href="${ORIGIN}/en/">
<link rel="alternate" hreflang="x-default" href="${ORIGIN}/">
<link rel="icon" href="/favicon.svg" type="image/svg+xml">
<link rel="apple-touch-icon" href="/apple-touch-icon.png">
<meta property="og:type" content="website">
<meta property="og:site_name" content="SignetMail">
<meta property="og:title" content="${attr(m.title)}">
<meta property="og:description" content="${attr(m.description)}">
<meta property="og:url" content="${url}">
<meta property="og:locale" content="${m.locale}">
<meta property="og:locale:alternate" content="${meta[other].locale}">
<meta property="og:image" content="${image}">
<meta property="og:image:width" content="1200">
<meta property="og:image:height" content="630">
<meta property="og:image:alt" content="${attr(m.ogAlt)}">
<meta name="twitter:card" content="summary_large_image">
<meta name="twitter:title" content="${attr(m.title)}">
<meta name="twitter:description" content="${attr(m.description)}">
<meta name="twitter:image" content="${image}">
<link rel="preload" href="/fonts/hanken-grotesk-latin-400-normal.woff2" as="font" type="font/woff2" crossorigin>
<link rel="preload" href="/fonts/young-serif-latin-ext-400-normal.woff2" as="font" type="font/woff2" crossorigin>
<style>${faces.join("\n")}</style>
${styleHead}
<script type="application/ld+json">${JSON.stringify(structuredData(lang)).replace(/</g, "\\u003c")}</script>`;
}

// ---------- telo ----------
const copyScript = `<script>
(function () {
  var copy = document.getElementById("mail-copy");
  if (!copy) return;
  copy.addEventListener("click", function () {
    var label = copy.textContent;
    var done = function () {
      copy.textContent = copy.getAttribute("data-copied");
      setTimeout(function () { copy.textContent = label; }, 1500);
    };
    try { navigator.clipboard.writeText(document.getElementById("mail-text").textContent).then(done, function () {}); } catch (e) {}
  });
})();
</script>`;

const demoScript = `<script>\n${readFileSync(resolve(here, "demo.js"), "utf8")}\n</script>`;

function bodyFor(lang) {
  const m = meta[lang];
  const d = dict[lang];
  let body = bodyPart.replace(ELEMENT, (whole, tag, before, key, after, inner) => {
    const value = d[key];
    return value === undefined ? whole : `<${tag}${before}data-i="${key}"${after}>${esc(value)}</${tag}>`;
  });
  for (const [from, to] of Object.entries(m.aria)) body = body.split(`aria-label="${from}"`).join(`aria-label="${attr(to)}"`);
  body = body.replace(/id="mail-copy"/, `id="mail-copy" data-copied="${attr(m.copied)}"`);
  // Jezikovno stikalo: povezavi, trenutni jezik je označen.
  body = body
    .replace(/(<a id="lang-sl"[^>]*?)\s*aria-current="true"/, "$1")
    .replace(/<a id="lang-sl"/, `<a id="lang-sl"${lang === "sl" ? ' aria-current="true"' : ""}`)
    .replace(/<a id="lang-en"/, `<a id="lang-en"${lang === "en" ? ' aria-current="true"' : ""}`);
  // Posnetki imajo vedno isto ime: ?v=<odtis> poskrbi, da brskalnik ob zamenjavi ne kaže stare slike iz predpomnilnika.
  body = body.replace(/\/shots\/__L__\/([\w-]+\.webp)/g, (whole, file) => {
    const path = resolve(here, "static", "shots", lang, file);
    return existsSync(path) ? `/shots/${lang}/${file}?v=${createHash("sha256").update(readFileSync(path)).digest("hex").slice(0, 8)}` : whole;
  });
  body = body.replaceAll("__L__", lang).replace("__BMC_CLASS__", cfg.buyMeACoffee ? "" : "hidden").replaceAll("__CMP__", lang === "sl" ? "/primerjava/" : "/en/compare/").replace("__BMC__", cfg.buyMeACoffee ? `https://buymeacoffee.com/${cfg.buyMeACoffee}` : "#");
  return `${body}\n${copyScript}\n${demoScript}`;
}

function page(lang) {
  return `<!doctype html>
<html lang="${meta[lang].lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
${headFor(lang)}
</head>
<body>
${bodyFor(lang)}
</body>
</html>
`;
}

// ---------- izpis ----------
mkdirSync(resolve(outDir, "en"), { recursive: true });
writeFileSync(out, page("sl"));
writeFileSync(resolve(outDir, "en/index.html"), page("en"));

// Stran zahvale (/hvala/): večjezična (sl/en/de/hr), gumba Buy me a coffee / GitHub Sponsors se pokažeta le, če sta v site/config.json vpisana.
const bmc = cfg.buyMeACoffee ? `https://buymeacoffee.com/${cfg.buyMeACoffee}` : "#";
const sponsors = cfg.githubSponsors ? `https://github.com/sponsors/${cfg.githubSponsors}` : "#";
mkdirSync(resolve(outDir, "hvala"), { recursive: true });
writeFileSync(
  resolve(outDir, "hvala/index.html"),
  readFileSync(resolve(here, "hvala.html"), "utf8")
    .replace("</head>", `<style>${faces.join("\n")}</style>\n</head>`)
    .replaceAll("__REPO__", cfg.repo)
    .replace("__EXE__", `${cfg.repo}/releases/latest/download/${cfg.exeAsset}`)
    .replace("__BMC_CLASS__", cfg.buyMeACoffee ? "" : "hidden")
    .replace("__SPONSORS_CLASS__", cfg.githubSponsors ? "" : "hidden")
    .replace("__BMC__", bmc)
    .replace("__SPONSORS__", sponsors),
);

// Primerjava (/primerjava/ in /en/compare/): SL besedilo v HTML, EN slovar v <script type="application/json" id="en-dict">.
const cmpSource = readFileSync(resolve(here, "compare.html"), "utf8");
const cmpEn = JSON.parse(cmpSource.match(/<script type="application\/json" id="en-dict">([\s\S]*?)<\/script>/)[1]);
const cmpBody = cmpSource.replace(/<script type="application\/json" id="en-dict">[\s\S]*?<\/script>\s*/, "");
const cmpMeta = {
  sl: { path: "/primerjava/", home: "/", title: "SignetMail v primerjavi: CodeTwo, Exclaimer, Signature 365", description: "Primerjava cen in funkcij orodij za e-poštne podpise: SignetMail, CodeTwo, Exclaimer in Signature 365. Izračun letnega stroška, podatki z javnih strani ponudnikov, pošteno o tem, kdaj je boljše izbrati drugega.", locale: "sl_SI" },
  en: { path: "/en/compare/", home: "/en/", title: "SignetMail compared: CodeTwo, Exclaimer, Signature 365", description: "Prices and features of e-mail signature tools compared: SignetMail, CodeTwo, Exclaimer and Signature 365. Yearly cost calculator, data from the vendors' public pages, and plainly when to choose someone else.", locale: "en_US" },
};
function cmpPage(lang) {
  const m = cmpMeta[lang];
  const url = `${ORIGIN}${m.path}`;
  const head = `<title>${esc(m.title)}</title>
<meta name="description" content="${attr(m.description)}">
<meta name="robots" content="index,follow,max-image-preview:large">
<meta name="theme-color" content="#0b1624">
<link rel="canonical" href="${url}">
<link rel="alternate" hreflang="sl" href="${ORIGIN}/primerjava/">
<link rel="alternate" hreflang="en" href="${ORIGIN}/en/compare/">
<link rel="alternate" hreflang="x-default" href="${ORIGIN}/primerjava/">
<link rel="icon" href="/favicon.svg" type="image/svg+xml">
<link rel="apple-touch-icon" href="/apple-touch-icon.png">
<meta property="og:type" content="website">
<meta property="og:site_name" content="SignetMail">
<meta property="og:title" content="${attr(m.title)}">
<meta property="og:description" content="${attr(m.description)}">
<meta property="og:url" content="${url}">
<meta property="og:locale" content="${m.locale}">
<meta property="og:image" content="${ORIGIN}/og.png">
<meta name="twitter:card" content="summary_large_image">
<link rel="preload" href="/fonts/hanken-grotesk-latin-400-normal.woff2" as="font" type="font/woff2" crossorigin>
<style>${faces.join("\n")}</style>`;
  let html = cmpBody.replace(ELEMENT, (whole, tag, before, key, after, inner) => {
    if (lang === "sl") return whole;
    const value = cmpEn[key];
    return value === undefined ? whole : `<${tag}${before}data-i="${key}"${after}>${value}</${tag}>`;
  });
  if (lang === "en") html = html.replace('aria-label="Tabela primerjave"', 'aria-label="Comparison table"');
  html = html
    .replace("__HEAD__", head)
    .replaceAll("__L__", lang)
    .replaceAll("__HOME__", m.home)
    .replace(/<a href="\/primerjava\/" id="lang-sl"/, `<a href="/primerjava/" id="lang-sl"${lang === "sl" ? ' aria-current="true"' : ""}`)
    .replace(/<a href="\/en\/compare\/" id="lang-en"/, `<a href="/en/compare/" id="lang-en"${lang === "en" ? ' aria-current="true"' : ""}`);
  return html;
}
mkdirSync(resolve(outDir, "primerjava"), { recursive: true });
mkdirSync(resolve(outDir, "en/compare"), { recursive: true });
writeFileSync(resolve(outDir, "primerjava/index.html"), cmpPage("sl"));
writeFileSync(resolve(outDir, "en/compare/index.html"), cmpPage("en"));

const staticDir = resolve(here, "static");
if (existsSync(staticDir)) cpSync(staticDir, outDir, { recursive: true });

const alternates = (indent) =>
  [["sl", "/"], ["en", "/en/"], ["x-default", "/"]]
    .map(([l, p]) => `${indent}<xhtml:link rel="alternate" hreflang="${l}" href="${ORIGIN}${p}"/>`)
    .join("\n");
writeFileSync(
  resolve(outDir, "sitemap.xml"),
  `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">
${["/", "/en/"].map((p) => `  <url>\n    <loc>${ORIGIN}${p}</loc>\n${alternates("    ")}\n  </url>`).join("\n")}
${[["/primerjava/", "/primerjava/"], ["/en/compare/", "/primerjava/"]].map(([p]) => `  <url>\n    <loc>${ORIGIN}${p}</loc>\n    <xhtml:link rel="alternate" hreflang="sl" href="${ORIGIN}/primerjava/"/>\n    <xhtml:link rel="alternate" hreflang="en" href="${ORIGIN}/en/compare/"/>\n  </url>`).join("\n")}
</urlset>
`,
);

console.log(`site: ${outDir} (sl ${page("sl").length} B, en ${page("en").length} B)`);
