// Build add-ina: esbuild za TypeScript, kopija HTML/CSS/ikon, manifest in config.json.
//
// Lokalni razvoj (privzeto) → dist/, manifest z vstavljenim URL-jem, config.json iz okolja:
//   SIGNETMAIL_ADDIN_URL  kje gostimo add-in             (privzeto https://localhost:3000)
//   SIGNETMAIL_API_URL    naslov SignetMail API-ja        (privzeto https://localhost:7180/)
//   SIGNETMAIL_DEV_AUTH   "true" = razvojna prijava z glavo X-SignetMail-Dev-User (privzeto true)
//   SIGNETMAIL_CLIENT_ID  Entra aplikacija za prijavo (Nested App Auth); brez tega ni prave prijave
//   SIGNETMAIL_TENANT_ID  tenant (privzeto "organizations")
//   SIGNETMAIL_API_SCOPE  (privzeto api://<client-id>/access_as_user)
//
// --hosted → ../SignetMail.Api/wwwroot/addin/ za gostovanje na API-ju (/addin/): manifest ostane predloga
//            (manifest.template.xml), config.json in manifest.xml sestavi API iz svojih nastavitev.
// --watch  → ob spremembi ponovno zgradi.

import { build, context } from "esbuild";
import { cp, mkdir, readFile, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const hosted = process.argv.includes("--hosted");
const watch = process.argv.includes("--watch");
const dist = hosted ? path.resolve(root, "../SignetMail.Api/wwwroot/addin") : path.join(root, "dist");

const addinUrl = (process.env.SIGNETMAIL_ADDIN_URL ?? "https://localhost:3000").replace(/\/+$/, "");
const apiUrl = process.env.SIGNETMAIL_API_URL ?? "https://localhost:7180/";
const devAuth = (process.env.SIGNETMAIL_DEV_AUTH ?? (hosted ? "false" : "true")).toLowerCase() === "true";
const clientId = process.env.SIGNETMAIL_CLIENT_ID ?? "";
const tenantId = process.env.SIGNETMAIL_TENANT_ID || "organizations";
const apiScope = process.env.SIGNETMAIL_API_SCOPE || (clientId ? `api://${clientId}/access_as_user` : "");

/** @type {import("esbuild").BuildOptions} */
const options = {
  absWorkingDir: root,
  entryPoints: {
    taskpane: "src/taskpane/taskpane.ts",
    commands: "src/commands/commands.ts",
    // Klasični Outlook in telefon (JS-only runtime): brez MSAL-a in brez relativnih URL-jev.
    // Gostovano: predloga, v katero API ob zahtevi vstavi svoj javni naslov (glej AddinEndpoints).
    [hosted ? "commands-classic.template" : "commands-classic"]: "src/commands/commands-classic.ts",
  },
  outdir: dist,
  bundle: true,
  // IIFE brez ES modulov: JS-only runtime klasičnega Outlooka ne podpira import/export.
  format: "iife",
  target: "es2017",
  sourcemap: watch ? "inline" : false,
  minify: !watch,
  logLevel: "info",
  define: {
    __SIGNETMAIL_API_URL__: JSON.stringify(hosted ? "__SIGNETMAIL_PUBLIC_URL__/" : apiUrl),
    __SIGNETMAIL_DEV_AUTH__: JSON.stringify(devAuth),
  },
};

async function copyStatic() {
  await mkdir(dist, { recursive: true });
  await cp(path.join(root, "assets"), path.join(dist, "assets"), { recursive: true });
  for (const file of ["src/taskpane/taskpane.html", "src/taskpane/taskpane.css", "src/commands/commands.html"]) {
    await cp(path.join(root, file), path.join(dist, path.basename(file)));
  }

  // Microsoft 365 posodobitev manifesta sprejme le z višjo različico. Ta se določi ob buildu iz časa (UTC):
  // 1.<dni od 1. 1. 2026>.<minuta dneva>.0 — vedno narašča, vsak del je pod 65535.
  const now = new Date();
  const days = Math.floor((now.getTime() - Date.UTC(2026, 0, 1)) / 86_400_000);
  const minutes = now.getUTCHours() * 60 + now.getUTCMinutes();
  const version = `1.${days}.${minutes}.0`;
  const manifest = (await readFile(path.join(root, "manifest.xml"), "utf8")).replace(/<Version>[^<]*<\/Version>/, `<Version>${version}</Version>`);
  if (hosted) {
    await writeFile(path.join(dist, "manifest.template.xml"), manifest);
    return;
  }

  await writeFile(path.join(dist, "manifest.xml"), manifest.replaceAll("{{ADDIN_URL}}", addinUrl));
  const runtimeConfig = {
    apiBaseUrl: apiUrl,
    devAuth,
    auth: clientId
      ? { clientId, authority: `https://login.microsoftonline.com/${tenantId}`, scope: apiScope }
      : undefined,
  };
  await writeFile(path.join(dist, "config.json"), `${JSON.stringify(runtimeConfig, null, 2)}\n`);
}

await rm(dist, { recursive: true, force: true });
await copyStatic();

const summary = hosted
  ? `${dist} (gostovano na API-ju, nastavitve iz API-ja)`
  : `dist/ · add-in: ${addinUrl} · API: ${apiUrl} · devAuth: ${devAuth} · prijava: ${clientId ? "Entra (NAA)" : "ne"}`;

if (watch) {
  const ctx = await context(options);
  await ctx.watch();
  console.log(`Opazujem spremembe … ${summary}`);
} else {
  await build(options);
  console.log(summary);
}
