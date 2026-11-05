// Builds the documentation site: docs/content/*.md -> static HTML (default: ../src/SignetMail.Api/wwwroot/docs).
// Features: sidebar navigation, per-page table of contents, callouts, client-side search, link/anchor check.
import { marked } from "marked";
import { copyFileSync, cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const contentDir = join(here, "content");
const outDir = resolve(process.argv[2] ?? join(here, "..", "src", "SignetMail.Api", "wwwroot", "docs"));

/** Navigation: order and grouping of pages (file names without .md). */
const nav = [
  { group: "Introduction", pages: ["index", "how-it-works", "requirements"] },
  { group: "Installation", pages: ["install-server", "entra-setup", "google-workspace", "delivery"] },
  { group: "Using the portal", pages: ["first-steps", "organizations", "signatures", "template-reference", "rules", "campaigns", "access", "audit", "mcp"] },
  { group: "Reference & operations", pages: ["configuration", "licensing", "security", "operations", "troubleshooting", "faq"] },
];

const fail = (message) => {
  console.error(`docs: ${message}`);
  process.exitCode = 1;
};

const slug = (text) =>
  text
    .toLowerCase()
    .replace(/<[^>]+>/g, "")
    .replace(/&[a-z]+;/g, "")
    .replace(/[^\p{L}\p{N}\s-]/gu, "")
    .trim()
    .replace(/\s+/g, "-");

const escapeHtml = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const stripTags = (html) => html.replace(/<[^>]+>/g, " ").replace(/&[a-z#0-9]+;/gi, " ").replace(/\s+/g, " ").trim();

// ---------- load pages ----------
const files = readdirSync(contentDir).filter((f) => f.endsWith(".md")).map((f) => f.slice(0, -3));
const ordered = nav.flatMap((g) => g.pages);
for (const name of ordered) if (!files.includes(name)) fail(`navigation lists "${name}" but content/${name}.md does not exist`);
for (const name of files) if (!ordered.includes(name)) fail(`content/${name}.md is not in the navigation`);

const pages = new Map();
for (const name of ordered) {
  const source = readFileSync(join(contentDir, `${name}.md`), "utf8");
  const headings = [];
  const used = new Map();
  const renderer = new marked.Renderer();
  renderer.heading = function ({ tokens, depth }) {
    const inner = this.parser.parseInline(tokens);
    let id = slug(inner);
    const n = used.get(id) ?? 0;
    used.set(id, n + 1);
    if (n) id = `${id}-${n}`;
    if (depth >= 2 && depth <= 3) headings.push({ depth, id, text: stripTags(inner) });
    return `<h${depth} id="${id}"><a class="anchor" href="#${id}" aria-label="Link to this section">#</a>${inner}</h${depth}>\n`;
  };
  renderer.table = function (token) {
    // Wrap tables so wide ones scroll on small screens.
    return `<div class="table-wrap">${marked.Renderer.prototype.table.call(this, token)}</div>`;
  };
  let html = marked.parse(source, { renderer, gfm: true });
  const title = /^#\s+(.+)$/m.exec(source)?.[1];
  if (!title) fail(`content/${name}.md has no # title`);
  // Callouts: > **Note.** / **Tip.** / **Warning.**
  html = html.replace(/<blockquote>\s*<p><strong>(Note|Tip|Warning)\.?<\/strong>/g, (_, kind) => `<blockquote class="callout ${kind.toLowerCase()}"><p><strong>${kind}.</strong>`);
  // Rewrite links between pages: foo.md#x -> foo.html#x
  const links = [];
  html = html.replace(/href="([a-z0-9-]+)\.md(#[^"]*)?"/g, (_, page, hash = "") => {
    links.push({ page, hash });
    return `href="${page}.html${hash}"`;
  });
  // Internal-only absolute guard: never leave links to .md behind.
  if (/href="[^"]*\.md["#]/.test(html)) fail(`content/${name}.md has a link to a .md file that was not recognised`);
  pages.set(name, { name, title, html, headings, links, text: stripTags(html) });
}

// ---------- validate links ----------
for (const page of pages.values()) {
  const ids = new Set([...page.html.matchAll(/ id="([^"]+)"/g)].map((m) => m[1]));
  for (const link of page.links) {
    const target = pages.get(link.page);
    if (!target) {
      fail(`${page.name}.md links to unknown page "${link.page}.md"`);
      continue;
    }
    if (link.hash && !new RegExp(` id="${link.hash.slice(1).replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}"`).test(target.html)) {
      fail(`${page.name}.md links to ${link.page}.md${link.hash}, but that anchor does not exist`);
    }
  }
  for (const m of page.html.matchAll(/href="#([^"]+)"/g)) if (!ids.has(m[1])) fail(`${page.name}.md has a broken in-page anchor #${m[1]}`);
}

// ---------- templates ----------
const nextPrev = (name) => {
  const i = ordered.indexOf(name);
  return { prev: i > 0 ? pages.get(ordered[i - 1]) : null, next: i < ordered.length - 1 ? pages.get(ordered[i + 1]) : null };
};

const layout = (page) => {
  const sidebar = nav
    .map(
      (g) =>
        `<div class="nav-group"><div class="nav-title">${escapeHtml(g.group)}</div>${g.pages
          .map((p) => `<a href="${p}.html"${p === page.name ? ' class="current" aria-current="page"' : ""}>${escapeHtml(p === "index" ? "Welcome" : pages.get(p).title)}</a>`)
          .join("")}</div>`,
    )
    .join("");
  const toc = page.headings.filter((h) => h.depth === 2);
  const tocHtml = toc.length > 1 ? `<aside class="toc" aria-label="On this page"><div class="nav-title">On this page</div>${toc.map((h) => `<a href="#${h.id}">${escapeHtml(h.text)}</a>`).join("")}</aside>` : "";
  const { prev, next } = nextPrev(page.name);
  const pager = `<nav class="pager">${prev ? `<a class="prev" href="${prev.name}.html"><span>Previous</span>${escapeHtml(prev.title)}</a>` : "<span></span>"}${next ? `<a class="next" href="${next.name}.html"><span>Next</span>${escapeHtml(next.title)}</a>` : ""}</nav>`;
  const isHome = page.name === "index";
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="theme-color" content="#eef0eb" media="(prefers-color-scheme: light)">
<meta name="theme-color" content="#121815" media="(prefers-color-scheme: dark)">
<title>${isHome ? "SignetMail documentation" : `${escapeHtml(page.title)} – SignetMail documentation`}</title>
<meta name="description" content="SignetMail documentation: install, configure and operate central e-mail signature management for Microsoft 365 and Google Workspace.">
<link rel="icon" href="assets/favicon.svg" type="image/svg+xml">
<link rel="preload" href="assets/fonts/familjen-grotesk-latin-600-normal.woff2" as="font" type="font/woff2" crossorigin>
<link rel="preload" href="assets/fonts/newsreader-latin-400-normal.woff2" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="assets/docs.css">
<script src="assets/docs.js" defer></script>
</head>
<body>
<header class="top">
  <button class="menu-btn" aria-label="Menu" aria-expanded="false" aria-controls="side">☰</button>
  <a class="brand" href="index.html"><img src="assets/favicon.svg" alt="" width="24" height="24"><span>SignetMail <em>docs</em></span></a>
  <div class="search"><input id="q" type="search" placeholder="Search the documentation…" autocomplete="off" aria-label="Search"><div id="results" class="results" hidden></div></div>
  <a class="portal-link" href="/portal/">Open portal</a>
</header>
<div class="shell">
<nav id="side" class="side" aria-label="Documentation">${sidebar}</nav>
<main class="content">
<article>
${page.html}
</article>
${pager}
<footer class="foot">SignetMail documentation · version ${escapeHtml(process.env.DOCS_VERSION ?? "main")}</footer>
</main>
${tocHtml}
</div>
</body>
</html>
`;
};

// ---------- write ----------
rmSync(outDir, { recursive: true, force: true });
mkdirSync(join(outDir, "assets"), { recursive: true });
for (const page of pages.values()) writeFileSync(join(outDir, `${page.name}.html`), layout(page));
copyFileSync(join(here, "assets", "docs.css"), join(outDir, "assets", "docs.css"));
copyFileSync(join(here, "assets", "docs.js"), join(outDir, "assets", "docs.js"));
cpSync(join(here, "assets", "fonts"), join(outDir, "assets", "fonts"), { recursive: true });
const favicon = join(here, "..", "src", "signetmail-portal", "public", "favicon.svg");
if (existsSync(favicon)) copyFileSync(favicon, join(outDir, "assets", "favicon.svg"));
else fail("portal favicon.svg not found");

const index = [...pages.values()].map((p) => ({
  page: `${p.name}.html`,
  title: p.title,
  sections: p.headings.map((h) => ({ id: h.id, title: h.text })),
  text: p.text,
}));
writeFileSync(join(outDir, "assets", "search-index.json"), JSON.stringify(index));

if (process.exitCode) {
  console.error("docs: build finished with errors");
} else {
  console.log(`docs: ${pages.size} pages written to ${outDir}`);
}
