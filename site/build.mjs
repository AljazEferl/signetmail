// Pretvori site/index.html (odlomek za Artifact) v polno stran za strežnik: node site/build.mjs [izhod]
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const out = resolve(process.argv[2] ?? resolve(here, "../deploy/cloud/site/index.html"));
const source = readFileSync(resolve(here, "index.html"), "utf8");
const split = source.indexOf('<div class="wrap">');
if (split < 0) throw new Error('site/index.html nima <div class="wrap">');

const html = `<!doctype html>
<html lang="sl">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
${source.slice(0, split).trim()}
</head>
<body>
${source.slice(split)}
</body>
</html>
`;
mkdirSync(dirname(out), { recursive: true });
writeFileSync(out, html);
console.log(`site: ${out} (${html.length} bytes)`);
