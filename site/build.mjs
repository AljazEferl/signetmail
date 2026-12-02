// Zgradi predstavitveno stran za strežnik: node site/build.mjs [izhod/index.html]
//
// Iz ene datoteke (site/index.html, slovensko besedilo + angleški slovar v <script>) nastaneta dve statični strani:
//   /          slovensko    (index.html)
//   /en/       angleško     (en/index.html)
// Vsaka ima svoj <title>, opis, canonical, hreflang, Open Graph in strukturirane podatke (JSON-LD).
// Prevod se vstavi ob gradnji, ne v brskalniku, da iskalniki in družabna omrežja vidijo pravo besedilo.
// Poleg tega se kopira site/static/ (pisave, favicon, og.png, robots.txt) in nastane sitemap.xml.
import { readFileSync, writeFileSync, mkdirSync, cpSync, existsSync, readdirSync } from "node:fs";
import { createHash } from "node:crypto";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const out = resolve(process.argv[2] ?? resolve(here, "../deploy/cloud/site/index.html"));
const outDir = dirname(out);
const ORIGIN = "https://signetmail.si";
const cfg = JSON.parse(readFileSync(resolve(here, "config.json"), "utf8"));
// Oznaka Product Hunt (svetla/temna glede na temo brskalnika); prazno, če v config.json ni productHunt.
const phBadge = cfg.productHunt && cfg.productHunt.postId
  ? `<a class="ph" href="${attr(cfg.productHunt.url)}" target="_blank" rel="noopener noreferrer"><picture><source media="(prefers-color-scheme: dark)" srcset="https://api.producthunt.com/widgets/embed-image/v1/featured.svg?post_id=${attr(cfg.productHunt.postId)}&amp;theme=dark"><img alt="SignetMail on Product Hunt" width="250" height="54" src="https://api.producthunt.com/widgets/embed-image/v1/featured.svg?post_id=${attr(cfg.productHunt.postId)}&amp;theme=light"></picture></a>`
  : "";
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
      "Centralno upravljanje e-poštnih podpisov za Outlook in Gmail. Podatki iz imenika, pravila, kampanje s pasico. Odprta koda pod AGPL-3.0: na lastnem strežniku brezplačno, brez omejitve uporabnikov.",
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
      "Central e-mail signature management for Outlook and Gmail. Directory data, rules, banner campaigns. Open source under the AGPL-3.0: free to self-host, with no user limit.",
    ogAlt: "SignetMail: consistent e-mail signatures from your directory",
    copied: "Copied",
    aria: {
      "Glavna navigacija": "Main navigation",
      "Jezik / Language": "Language",
      "Primerjava: neenotni podpisi danes in enoten podpis s SignetMail": "Comparison: inconsistent signatures today and one consistent signature with SignetMail",
      "Prikaz: sprememba naziva v imeniku posodobi podpis": "Demo: changing a title in the directory updates the signature",
      "Prikaz: podatki iz imenika posodobijo podpis v treh odjemalcih": "Demo: directory data updates the signature in three mail clients",
      "Odjemalec": "Mail client",
      "Težave, ki jih rešuje": "Problems it solves",
      "Imenik gre v SignetMail, ta pa podpis dostavi v Outlook in Gmail": "The directory feeds SignetMail, which delivers the signature to Outlook and Gmail",
      "Primer predloge v Liquidu": "Example of a Liquid template",
      Noga: "Footer",
    },
  },
};

const faqKeys = [1, 2, 3, 4, 5, 6, 7, 8, 9];
// Kratka dejstva za strukturirane podatke in llms.txt (AI orodja jih berejo dobesedno, zato morajo biti točna).
const FEATURES = {
  en: [
    "Central email signature management for Microsoft 365 (Outlook) and Google Workspace (Gmail)",
    "Signature designer with layouts, or custom HTML and CSS",
    "Employee details from Microsoft Entra ID or the Google Workspace directory",
    "Rules by group, department or person; campaign banners with start and end dates",
    "Outlook add-in for new Outlook, Outlook on the web and Mac",
    "Windows agent for classic Outlook",
    "Gmail signatures set server-side through the Gmail API",
    "Exchange Online transport rule as a fallback for phones",
    "Self-hosted (Docker or Windows installer) or hosted in the EU",
  ],
  sl: [
    "Centralno upravljanje e-poštnih podpisov za Microsoft 365 (Outlook) in Google Workspace (Gmail)",
    "Oblikovalec podpisov s postavitvami ali lasten HTML in CSS",
    "Podatki zaposlenih iz Microsoft Entra ID ali imenika Google Workspace",
    "Pravila po skupinah, oddelkih ali osebah; pasice za kampanje z datumom začetka in konca",
    "Dodatek za Outlook: novi Outlook, Outlook na spletu in Mac",
    "Agent za klasični Outlook na Windows",
    "Gmail podpisi, nastavljeni na strežniku prek Gmail API",
    "Pravilo v Exchange Online kot rezerva za telefone",
    "Strežnik pri vas (Docker ali namestitveni program za Windows) ali gostovanje v EU",
  ],
};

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
        alternateName: ["Signet Mail"],
        url: `${ORIGIN}/`,
        logo: `${ORIGIN}/apple-touch-icon.png`,
        email: "info@signetmail.si",
        areaServed: "Europe",
        sameAs: [cfg.repo, ...(cfg.sameAs ?? [])].filter(Boolean),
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
        alternateName: "Signet Mail",
        applicationCategory: "BusinessApplication",
        applicationSubCategory: "Email signature management",
        operatingSystem: "Web, Windows, Linux (Docker)",
        isAccessibleForFree: true,
        featureList: FEATURES[lang],
        screenshot: ["editor-light.webp", "sig-light.webp", "rules-light.webp"].map((f) => `${ORIGIN}/shots/${lang}/${f}`),
        softwareHelp: { "@type": "CreativeWork", url: "https://app.signetmail.si/docs/" },
        inLanguage: m.lang,
        publisher: { "@id": `${ORIGIN}/#organization` },
        offers: [
          { "@type": "Offer", name: m.lang === "sl" ? "Na svojem strežniku" : "Self-hosted", price: "0", priceCurrency: "EUR", description: m.lang === "sl" ? "Odprta koda (AGPL-3.0): brezplačno z vsemi funkcijami, brez omejitve uporabnikov" : "Open source (AGPL-3.0): free with every feature and no user limit" },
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
for (const [family, file, variants] of [
  ["Familjen Grotesk", "familjen-grotesk", [["400", "normal"], ["500", "normal"], ["600", "normal"], ["700", "normal"]]],
  ["Newsreader", "newsreader", [["400", "normal"], ["400", "italic"], ["500", "normal"], ["600", "normal"]]],
]) {
  for (const [weight, style] of variants) {
    for (const [subset, range] of [["latin-ext", LATIN_EXT], ["latin", LATIN]]) {
      faces.push(
        `@font-face{font-family:"${family}";font-style:${style};font-display:swap;font-weight:${weight};src:url(/fonts/${file}-${subset}-${weight}-${style}.woff2) format("woff2");unicode-range:${range}}`,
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
<meta name="theme-color" content="#eef0eb" media="(prefers-color-scheme: light)">
<meta name="theme-color" content="#121815" media="(prefers-color-scheme: dark)">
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
<link rel="preload" href="/fonts/familjen-grotesk-latin-600-normal.woff2" as="font" type="font/woff2" crossorigin>
<link rel="preload" href="/fonts/newsreader-latin-400-normal.woff2" as="font" type="font/woff2" crossorigin>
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

// Prijava na pilot: oddaja ne ustvari instance, samo zahtevo, ki jo pregledamo. Stranka takoj dobi
// naslov strani za uvajanje, zato ga pokažemo kot povezavo in je ne skrijemo v e-pošto.
const pilotText = {
  sl: {
    sending: "Pošiljam …",
    sent: "Hvala. Odprite spodnjo stran in od tam naprej postavimo vaš preizkus:",
    failed: "Prijave ni bilo mogoče poslati. Pišite nam na info@signetmail.si in uredimo.",
    full: "Trenutno teče toliko pilotov, kolikor jih zmoremo spremljati. Pišite nam in vas uvrstimo na vrsto.",
    terms: "Potrdite pogoje in pogodbo o obdelavi osebnih podatkov.",
  },
  en: {
    sending: "Sending …",
    sent: "Thank you. Open the page below and we will set your trial up from there:",
    failed: "The application could not be sent. Write to us at info@signetmail.si and we will sort it out.",
    full: "We are currently running as many trials as we can look after. Write to us and we will put you in the queue.",
    terms: "Please accept the terms and the data processing agreement.",
  },
};

const pilotScript = (lang) => `<script>
(function () {
  var form = document.getElementById("pilot-form");
  if (!form) return;
  var T = ${JSON.stringify(pilotText[lang])};
  form.addEventListener("submit", function (e) {
    e.preventDefault();
    var msg = document.getElementById("pilot-msg");
    var button = form.querySelector("button[type=submit]");
    if (!form.acceptTerms.checked) { msg.textContent = T.terms; return; }
    msg.textContent = T.sending;
    button.disabled = true;
    fetch("${cfg.pilotRequest || "https://app.signetmail.si/api/public/pilot-request"}", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        company: form.company.value.trim(),
        domain: form.domain.value.trim(),
        contactName: form.contactName.value.trim(),
        contactEmail: form.contactEmail.value.trim(),
        platform: (form.querySelector("input[name=platform]:checked") || {}).value || "entra",
        acceptTerms: true
      })
    }).then(function (r) {
      if (r.status === 503) { msg.textContent = T.full; button.disabled = false; return null; }
      if (r.status === 400) {
        // Napake preverjanja povemo po imenu, da uporabnik ve, kaj popraviti.
        return r.json().then(function (p) {
          var e = p && p.errors, first = null;
          for (var k in e) { if (e[k] && e[k].length) { first = e[k][0]; break; } }
          msg.textContent = first || T.failed;
          button.disabled = false;
          return null;
        }, function () { msg.textContent = T.failed; button.disabled = false; return null; });
      }
      if (!r.ok) { msg.textContent = T.failed; button.disabled = false; return null; }
      return r.json();
    }).then(function (data) {
      if (!data) return;
      msg.textContent = T.sent + " ";
      var a = document.createElement("a");
      a.href = data.onboardingUrl;
      a.textContent = data.onboardingUrl;
      msg.appendChild(a);
      Array.prototype.forEach.call(form.querySelectorAll("input"), function (i) { i.disabled = true; });
    }).catch(function () {
      msg.textContent = T.failed;
      button.disabled = false;
    });
  });
})();
</script>`;

function bodyFor(lang) {
  const m = meta[lang];
  const d = dict[lang];
  let body = bodyPart.replace(ELEMENT, (whole, tag, before, key, after, inner) => {
    const value = d[key];
    return value === undefined ? whole : `<${tag}${before}data-i="${key}"${after}>${esc(value)}</${tag}>`;
  });
  for (const [from, to] of Object.entries(m.aria)) body = body.split(`aria-label="${from}"`).join(`aria-label="${attr(to)}"`);
  if (lang === "en") body = body.replace('id="f-title" value="Vodja prodaje"', 'id="f-title" value="Head of Sales"');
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
  body = body.replace("__PH_BADGE__", phBadge).replaceAll("__L__", lang).replace("__BMC_CLASS__", cfg.buyMeACoffee ? "" : "hidden").replaceAll("__CMP__", lang === "sl" ? "/primerjava/" : "/en/compare/").replaceAll("__GUIDES__", lang === "sl" ? "/vodici/" : "/en/guides/").replaceAll("__GEN__", lang === "sl" ? "/generator-podpisov/" : "/en/email-signature-generator/").replaceAll("__GW_TOOLS__", lang === "sl" ? "/vodici/orodja-za-podpise-google-workspace/" : "/en/guides/google-workspace-email-signature-software/").replaceAll("__GW_WIDE__", lang === "sl" ? "/vodici/podpisi-google-workspace/" : "/en/guides/google-workspace-email-signatures/").replace("__BMC__", cfg.buyMeACoffee ? `https://buymeacoffee.com/${cfg.buyMeACoffee}` : "#");
  return `${body}\n${copyScript}\n${demoScript}\n${pilotScript(lang)}`;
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
<meta name="theme-color" content="#eef0eb">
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
<link rel="preload" href="/fonts/familjen-grotesk-latin-600-normal.woff2" as="font" type="font/woff2" crossorigin>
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

// Generator podpisov (/generator-podpisov/ in /en/email-signature-generator/): brezplačno orodje, SL v HTML, EN slovar v en-dict.
const genSource = readFileSync(resolve(here, "generator.html"), "utf8");
const genEn = JSON.parse(genSource.match(/<script type="application\/json" id="en-dict">([\s\S]*?)<\/script>/)[1]);
const genBody = genSource.replace(/<script type="application\/json" id="en-dict">[\s\S]*?<\/script>\s*/, "");
const genMeta = {
  sl: { path: "/generator-podpisov/", home: "/", guides: "/vodici/", cmp: "/primerjava/", locale: "sl_SI",
    title: "Brezplačen generator e-poštnega podpisa za Gmail in Outlook",
    description: "Brezplačno ustvarite profesionalen e-poštni podpis za Gmail, Outlook in Apple Mail: vpišite podatke, izberite videz, kopirajte. Brez registracije, z navodili za vstavljanje." },
  en: { path: "/en/email-signature-generator/", home: "/en/", guides: "/en/guides/", cmp: "/en/compare/", locale: "en_US",
    title: "Free email signature generator for Gmail and Outlook",
    description: "Create a professional email signature for Gmail, Outlook and Apple Mail for free: enter your details, pick a layout, copy. No sign-up, with step-by-step instructions to add it." },
};
const genFaq = { sl: [], en: [] };
for (const lang of ["sl", "en"]) {
  for (let i = 1; i <= 5; i++) {
    const q = lang === "en" ? genEn[`g.q${i}`] : genBody.match(new RegExp(`data-i="g\\.q${i}">([^<]*)<`))[1];
    const a = lang === "en" ? genEn[`g.a${i}`] : genBody.match(new RegExp(`data-i="g\\.a${i}">([^<]*)<`))[1];
    genFaq[lang].push({ "@type": "Question", name: q, acceptedAnswer: { "@type": "Answer", text: a } });
  }
}
function genPage(lang) {
  const m = genMeta[lang];
  const url = `${ORIGIN}${m.path}`;
  const ld = [
    { "@context": "https://schema.org", "@type": "WebApplication", name: m.title, url, applicationCategory: "BusinessApplication", operatingSystem: "Any", inLanguage: lang, isAccessibleForFree: true, offers: { "@type": "Offer", price: "0", priceCurrency: "EUR" }, publisher: { "@type": "Organization", name: "SignetMail", url: ORIGIN } },
    { "@context": "https://schema.org", "@type": "FAQPage", mainEntity: genFaq[lang] },
  ];
  const head = `<title>${esc(m.title)}</title>
<meta name="description" content="${attr(m.description)}">
<meta name="robots" content="index,follow,max-image-preview:large">
<meta name="theme-color" content="#eef0eb">
<link rel="canonical" href="${url}">
<link rel="alternate" hreflang="sl" href="${ORIGIN}${genMeta.sl.path}">
<link rel="alternate" hreflang="en" href="${ORIGIN}${genMeta.en.path}">
<link rel="alternate" hreflang="x-default" href="${ORIGIN}${genMeta.en.path}">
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
<link rel="preload" href="/fonts/familjen-grotesk-latin-600-normal.woff2" as="font" type="font/woff2" crossorigin>
${ld.map((x) => `<script type="application/ld+json">${JSON.stringify(x).replace(/</g, "\\u003c")}</script>`).join("\n")}
<style>${faces.join("\n")}</style>`;
  let html = genBody.replace(ELEMENT, (whole, tag, before, key, after) => {
    if (lang === "sl") return whole;
    const value = genEn[key];
    return value === undefined ? whole : `<${tag}${before}data-i="${key}"${after}>${esc(value)}</${tag}>`;
  });
  if (lang === "en") {
    // Besedilo v praznih poljih in opisi za bralnike zaslona.
    html = html.replace(/<[^>]*\sdata-i-(ph|aria)="([^"]+)"[^>]*>/g, (tag, kind, key) => {
      const value = genEn[key];
      if (value === undefined) return tag;
      return tag.replace(kind === "ph" ? /placeholder="[^"]*"/ : /aria-label="[^"]*"/, `${kind === "ph" ? "placeholder" : "aria-label"}="${attr(value)}"`);
    });
  }
  const ads = cfg.adsense && cfg.adsense.client && cfg.adsense.slot;
  html = ads
    ? html.replace('<aside class="ad" id="ad-slot" hidden>', '<aside class="ad" id="ad-slot">')
        .replace("__AD__", `<ins class="adsbygoogle" style="display:block" data-ad-client="${attr(cfg.adsense.client)}" data-ad-slot="${attr(cfg.adsense.slot)}" data-ad-format="auto" data-full-width-responsive="true"></ins><script>(window.adsbygoogle=window.adsbygoogle||[]).push({});</script>`)
        .replace("</head>", `<script async src="https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js?client=${attr(cfg.adsense.client)}" crossorigin="anonymous"></script>\n</head>`)
    : html.replace(/\s*<aside class="ad" id="ad-slot" hidden>[\s\S]*?<\/aside>/, "");
  return html
    .replace("__HEAD__", head)
    .replace("__PH_BADGE__", phBadge)
    .replaceAll("__L__", lang)
    .replaceAll("__UPLOAD__", cfg.generatorUpload || "https://app.signetmail.si/api/public/generator/image")
    .replaceAll("__HOME__", m.home)
    .replaceAll("__GUIDES__", m.guides)
    .replaceAll("__CMP__", m.cmp)
    .replace(/<a href="\/generator-podpisov\/" id="lang-sl"/, `<a href="/generator-podpisov/" id="lang-sl"${lang === "sl" ? ' aria-current="true"' : ""}`)
    .replace(/<a href="\/en\/email-signature-generator\/" id="lang-en"/, `<a href="/en/email-signature-generator/" id="lang-en"${lang === "en" ? ' aria-current="true"' : ""}`);
}
for (const lang of ["sl", "en"]) {
  mkdirSync(resolve(outDir, genMeta[lang].path.slice(1)), { recursive: true });
  writeFileSync(resolve(outDir, genMeta[lang].path.slice(1), "index.html"), genPage(lang));
}

// ---------- vodiči (/vodici/…, /en/guides/…) ----------
// Vsak vodič je site/guides/<id>.html: JSON z meta podatki in <article lang="sl"> ter <article lang="en">.
const guideShell = readFileSync(resolve(here, "guide.html"), "utf8");
const guideDir = resolve(here, "guides");
const guideUi = {
  sl: { home: "/", homeLabel: "Na glavno stran", guides: "/vodici/", guidesLabel: "Vodiči", cmp: "/primerjava/", cmpLabel: "Primerjava", updated: "Posodobljeno", more: "Več vodičev",
    ctaT: "Preizkusite SignetMail brezplačno", ctaP: "Med javno beto brezplačno, z vsemi funkcijami in brez kartice. Pilotnim podjetjem pomagamo pri postavitvi.", ctaDl: "Prenesite SignetMail", ctaHome: "Kako deluje",
    indexTitle: "Vodiči za e-poštne podpise", indexDesc: "Praktični vodiči za enotne e-poštne podpise v Microsoft 365, Outlooku in Google Workspace.", indexEyebrow: "Vodiči", indexLead: "Kako poenotiti podpise v Outlooku, na telefonu in v Gmailu: kaj zmore sistem sam in kje pomaga orodje.", locale: "sl_SI" },
  en: { home: "/en/", homeLabel: "Back to home", guides: "/en/guides/", guidesLabel: "Guides", cmp: "/en/compare/", cmpLabel: "Comparison", updated: "Updated", more: "More guides",
    ctaT: "Try SignetMail for free", ctaP: "Free during the public beta, with every feature and no card. We help pilot companies with the setup.", ctaDl: "Download SignetMail", ctaHome: "How it works",
    indexTitle: "E-mail signature guides", indexDesc: "Practical guides to consistent e-mail signatures in Microsoft 365, Outlook and Google Workspace.", indexEyebrow: "Guides", indexLead: "How to standardize signatures in Outlook, on phones and in Gmail: what the platform does on its own and where a tool helps.", locale: "en_US" },
};
const guides = (existsSync(guideDir) ? readdirSync(guideDir).filter((f) => f.endsWith(".html")).sort() : []).map((file) => {
  const raw = readFileSync(resolve(guideDir, file), "utf8");
  const info = JSON.parse(raw.match(/<script type="application\/json" id="meta">([\s\S]*?)<\/script>/)[1]);
  const body = {};
  for (const lang of ["sl", "en"]) body[lang] = raw.match(new RegExp(`<article lang="${lang}">([\\s\\S]*?)<\\/article>`))[1].trim();
  return { id: file.replace(/\.html$/, ""), info, body };
});
const fmtDate = (iso, lang) => new Date(`${iso}T12:00:00Z`).toLocaleDateString(lang === "sl" ? "sl-SI" : "en-GB", { day: "numeric", month: "long", year: "numeric" });
/** Vprašanja in odgovori iz razdelka »Pogosta vprašanja« vodiča (h3 + odstavki do naslednjega h3). */
function guideFaq(body) {
  const start = body.search(/<h2>(Pogosta vprašanja|Frequently asked questions)<\/h2>/);
  if (start < 0) return [];
  const part = body.slice(start).split(/<h2>/)[1] ?? "";
  const text = (html) => html.replace(/<[^>]+>/g, "").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&amp;/g, "&").replace(/\s+/g, " ").trim();
  return [...part.matchAll(/<h3>([\s\S]*?)<\/h3>([\s\S]*?)(?=<h3>|$)/g)]
    .map(([, q, a]) => ({ "@type": "Question", name: text(q), acceptedAnswer: { "@type": "Answer", text: text(a) } }))
    .filter((x) => x.name && x.acceptedAnswer.text);
}
function guideHead(lang, { title, description, url, slPath, enPath, type, published, faq = [] }) {
  const article = { "@type": "Article", headline: title, description, inLanguage: lang, dateModified: published, datePublished: published, mainEntityOfPage: url, author: { "@type": "Organization", name: "SignetMail", url: `${ORIGIN}/` }, publisher: { "@type": "Organization", name: "SignetMail", logo: { "@type": "ImageObject", url: `${ORIGIN}/apple-touch-icon.png` } }, image: `${ORIGIN}/og.png`, about: { "@type": "SoftwareApplication", name: "SignetMail", applicationCategory: "BusinessApplication", url: `${ORIGIN}${lang === "sl" ? "/" : "/en/"}` } };
  const ld = type === "article"
    ? { "@context": "https://schema.org", "@graph": faq.length ? [article, { "@type": "FAQPage", inLanguage: lang, mainEntity: faq }] : [article] }
    : { "@context": "https://schema.org", "@type": "CollectionPage", name: title, description, inLanguage: lang, url };
  return `<title>${esc(title)}</title>
<meta name="description" content="${attr(description)}">
<meta name="robots" content="index,follow,max-image-preview:large">
<meta name="theme-color" content="#eef0eb">
<link rel="canonical" href="${url}">
<link rel="alternate" hreflang="sl" href="${ORIGIN}${slPath}">
<link rel="alternate" hreflang="en" href="${ORIGIN}${enPath}">
<link rel="alternate" hreflang="x-default" href="${ORIGIN}${enPath}">
<link rel="icon" href="/favicon.svg" type="image/svg+xml">
<link rel="apple-touch-icon" href="/apple-touch-icon.png">
<meta property="og:type" content="${type === "article" ? "article" : "website"}">
<meta property="og:site_name" content="SignetMail">
<meta property="og:title" content="${attr(title)}">
<meta property="og:description" content="${attr(description)}">
<meta property="og:url" content="${url}">
<meta property="og:locale" content="${guideUi[lang].locale}">
<meta property="og:image" content="${ORIGIN}/og.png">
<meta name="twitter:card" content="summary_large_image">
<link rel="preload" href="/fonts/familjen-grotesk-latin-600-normal.woff2" as="font" type="font/woff2" crossorigin>
<style>${faces.join("\n")}</style>
<script type="application/ld+json">${JSON.stringify(ld).replace(/</g, "\\u003c")}</script>`;
}
function guideShellFill(lang, { head, eyebrow, h1, lead, meta, body, slPath, enPath }) {
  const ui = guideUi[lang];
  return guideShell
    .replace("__HEAD__", head)
    .replaceAll("__L__", lang)
    .replaceAll("__HOME__", ui.home)
    .replaceAll("__HOME_LABEL__", ui.homeLabel)
    .replaceAll("__GUIDES__", ui.guides)
    .replaceAll("__GUIDES_LABEL__", ui.guidesLabel)
    .replace("__CRUMB_LABEL__", lang === "sl" ? "Pot" : "Breadcrumb")
    .replace("__CMP__", ui.cmp)
    .replace("__CMP_LABEL__", ui.cmpLabel)
    .replace("__GEN__", lang === "sl" ? "/generator-podpisov/" : "/en/email-signature-generator/")
    .replace("__GEN_LABEL__", lang === "sl" ? "Generator podpisov" : "Signature generator")
    .replace("__SL_PATH__", slPath)
    .replace("__EN_PATH__", enPath)
    .replace("__SL_CUR__", lang === "sl" ? ' aria-current="true"' : "")
    .replace("__EN_CUR__", lang === "en" ? ' aria-current="true"' : "")
    .replace("__H1__", esc(h1))
    .replace("__LEAD__", esc(lead))
    .replace("__META__", meta)
    .replace("__BODY__", body);
}
function writePage(path, html) {
  mkdirSync(resolve(outDir, `.${path}`), { recursive: true });
  writeFileSync(resolve(outDir, `.${path}index.html`), html);
}
for (const g of guides) {
  for (const lang of ["sl", "en"]) {
    const m = g.info[lang];
    const ui = guideUi[lang];
    const others = guides.filter((o) => o !== g).map((o) => `<li><a href="${o.info[lang].path}">${esc(o.info[lang].h1)}</a></li>`).join("");
    const body = `<article>
${g.body[lang]}
<div class="cta"><div><h2>${esc(ui.ctaT)}</h2><p>${esc(ui.ctaP)}</p></div><div class="btns"><a class="btn primary" href="/hvala/?d=exe">${esc(ui.ctaDl)}</a><a class="btn" href="${ui.home}">${esc(ui.ctaHome)}</a></div></div>
${others ? `<nav class="more" aria-label="${attr(ui.more)}"><h2>${esc(ui.more)}</h2><ul>${others}</ul></nav>` : ""}
</article>`;
    writePage(m.path, guideShellFill(lang, {
      head: guideHead(lang, { title: m.title, description: m.description, url: `${ORIGIN}${m.path}`, slPath: g.info.sl.path, enPath: g.info.en.path, type: "article", published: g.info.updated, faq: guideFaq(g.body[lang]) }),
      eyebrow: m.eyebrow, h1: m.h1, lead: m.lead,
      meta: `<p class="meta">${esc(ui.updated)}: ${esc(fmtDate(g.info.updated, lang))}</p>`,
      body, slPath: g.info.sl.path, enPath: g.info.en.path,
    }));
  }
}
for (const lang of ["sl", "en"]) {
  const ui = guideUi[lang];
  const cards = guides.map((g) => `<a href="${g.info[lang].path}"><h2>${esc(g.info[lang].h1)}</h2><p>${esc(g.info[lang].description)}</p></a>`).join("\n");
  writePage(ui.guides, guideShellFill(lang, {
    head: guideHead(lang, { title: `${ui.indexTitle} | SignetMail`, description: ui.indexDesc, url: `${ORIGIN}${ui.guides}`, slPath: guideUi.sl.guides, enPath: guideUi.en.guides, type: "index" }),
    eyebrow: ui.indexEyebrow, h1: ui.indexTitle, lead: ui.indexLead, meta: "",
    body: `<div class="guides">\n${cards}\n</div>`, slPath: guideUi.sl.guides, enPath: guideUi.en.guides,
  }));
}

// ---------- preusmeritve z združenih strani ----------
// Caddy servira statične datoteke in ne pozna pravil za preusmeritve, zato stara pot ostane kot stran,
// ki takoj odpelje na novo. Canonical in noindex povesta iskalniku, katera je prava.
const REDIRECTS = {
  "/vodici/enoten-podpis-gmail-vsi-uporabniki/": "/vodici/podpisi-google-workspace/",
  "/en/guides/company-wide-gmail-signature/": "/en/guides/google-workspace-email-signatures/",
};
for (const [from, to] of Object.entries(REDIRECTS)) {
  writePage(from, `<!doctype html>
<html lang="${from.startsWith("/en/") ? "en" : "sl"}">
<head>
<meta charset="utf-8">
<title>${esc(ORIGIN + to)}</title>
<meta name="robots" content="noindex, follow">
<link rel="canonical" href="${ORIGIN}${to}">
<meta http-equiv="refresh" content="0; url=${to}">
</head>
<body><p><a href="${to}">${esc(ORIGIN + to)}</a></p></body>
</html>
`);
}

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
${[[guideUi.sl.guides, guideUi.en.guides], ...guides.map((g) => [g.info.sl.path, g.info.en.path])].flatMap(([sl, en]) => [sl, en].map((p) => `  <url>\n    <loc>${ORIGIN}${p}</loc>\n    <xhtml:link rel="alternate" hreflang="sl" href="${ORIGIN}${sl}"/>\n    <xhtml:link rel="alternate" hreflang="en" href="${ORIGIN}${en}"/>\n  </url>`)).join("\n")}
${[genMeta.sl.path, genMeta.en.path].map((p) => `  <url>\n    <loc>${ORIGIN}${p}</loc>\n    <xhtml:link rel="alternate" hreflang="sl" href="${ORIGIN}${genMeta.sl.path}"/>\n    <xhtml:link rel="alternate" hreflang="en" href="${ORIGIN}${genMeta.en.path}"/>\n  </url>`).join("\n")}
${[["/primerjava/", "/primerjava/"], ["/en/compare/", "/primerjava/"]].map(([p]) => `  <url>\n    <loc>${ORIGIN}${p}</loc>\n    <xhtml:link rel="alternate" hreflang="sl" href="${ORIGIN}/primerjava/"/>\n    <xhtml:link rel="alternate" hreflang="en" href="${ORIGIN}/en/compare/"/>\n  </url>`).join("\n")}
</urlset>
`,
);

// ---------- llms.txt (povzetek za AI orodja, https://llmstxt.org) in llms-full.txt (celotni vodiči v besedilu) ----------
const plain = (html) => html
  .replace(/<(script|style)[\s\S]*?<\/\1>/g, "")
  .replace(/<\/b>\s*<p>/g, ": ")
  .replace(/<h2>([\s\S]*?)<\/h2>/g, "\n\n## $1\n")
  .replace(/<h3>([\s\S]*?)<\/h3>/g, "\n\n### $1\n")
  .replace(/<li>/g, "\n- ")
  .replace(/<\/(p|div|tr|pre|ol|ul|table)>/g, "\n")
  .replace(/<\/t[dh]>/g, " | ")
  .replace(/<[^>]+>/g, "")
  .replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&amp;/g, "&").replace(/&nbsp;/g, " ")
  .replace(/[ \t]+/g, " ").replace(/\n[ \t]+/g, "\n").replace(/\n{3,}/g, "\n\n").replace(/\n\n(?=- )/g, "\n").trim();
const guideLinks = (lang) => guides.map((g) => `- [${g.info[lang].h1}](${ORIGIN}${g.info[lang].path}): ${g.info[lang].description}`).join("\n");
const llms = `# SignetMail

> SignetMail is central email signature management software for Microsoft 365 (Outlook) and Google Workspace (Gmail). Administrators design signatures once; SignetMail fills in each employee's details from the directory and delivers the signature to Outlook and Gmail automatically. It runs on your own server (Docker or Windows) or hosted in the EU. Open source under the AGPL-3.0: free to self-host, with hosting offered as a paid service.

Key facts:
${FEATURES.en.map((f) => `- ${f}`).join("\n")}
- Pricing: free with every feature during the public beta; plans for larger organizations and hosting will follow after the beta.
- Status: public beta. Works in Outlook on Windows, Mac, the web, iOS and Android, and in Gmail.
- Alternative to: CodeTwo Email Signatures 365, Exclaimer, Signature 365, Letsignit, WiseStamp.
- Made in Maribor, Slovenia. Contact: info@signetmail.si
- Also written as: Signet Mail

## Product

- [Home (English)](${ORIGIN}/en/): features, pricing and FAQ
- [Domov (slovenščina)](${ORIGIN}/): ista vsebina v slovenščini
- [Comparison with CodeTwo, Exclaimer and Signature 365](${ORIGIN}/en/compare/)
- [Free email signature generator for Gmail and Outlook](${ORIGIN}${genMeta.en.path}): create a single signature and copy it into Gmail, Outlook or Apple Mail
- [Documentation](https://app.signetmail.si/docs/): installation, Microsoft 365 and Google Workspace setup, rules, templates
- [Downloads and releases](${cfg.repo}/releases)

## Guides

${guideLinks("en")}

## Vodiči (slovenščina)

${guideLinks("sl")}

## Optional

- [Full text of all English guides](${ORIGIN}/llms-full.txt)
`;
writeFileSync(resolve(outDir, "llms.txt"), llms);
writeFileSync(
  resolve(outDir, "llms-full.txt"),
  `# SignetMail — guides (full text)\n\n> ${FEATURES.en[0]}. Source: ${ORIGIN}/en/guides/\n\n` +
    guides.map((g) => `# ${g.info.en.h1}\n\nURL: ${ORIGIN}${g.info.en.path}\nUpdated: ${g.info.updated}\n\n${g.info.en.lead}\n\n${plain(g.body.en)}`).join("\n\n---\n\n") + "\n",
);

console.log(`site: ${outDir} (sl ${page("sl").length} B, en ${page("en").length} B)`);
