// Build add-ina v dist/: esbuild za TypeScript, kopija HTML/CSS/ikon, manifest z vstavljenim URL-jem.
//
// Okoljske spremenljivke:
//   SIGNETMAIL_ADDIN_URL  kje gostimo add-in             (privzeto https://localhost:3000)
//   SIGNETMAIL_API_URL    naslov SignetMail API-ja        (privzeto https://localhost:7180/)
//   SIGNETMAIL_DEV_AUTH   "true" = razvojna prijava z glavo X-SignetMail-Dev-User (privzeto true)
//
// Argument --watch: ob spremembi ponovno zgradi.

import { build, context } from "esbuild";
import { cp, mkdir, readFile, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const dist = path.join(root, "dist");

const addinUrl = (process.env.SIGNETMAIL_ADDIN_URL ?? "https://localhost:3000").replace(/\/+$/, "");
const apiUrl = process.env.SIGNETMAIL_API_URL ?? "https://localhost:7180/";
const devAuth = (process.env.SIGNETMAIL_DEV_AUTH ?? "true").toLowerCase() === "true";
const watch = process.argv.includes("--watch");

/** @type {import("esbuild").BuildOptions} */
const options = {
  absWorkingDir: root,
  entryPoints: {
    taskpane: "src/taskpane/taskpane.ts",
    commands: "src/commands/commands.ts",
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
    __SIGNETMAIL_API_URL__: JSON.stringify(apiUrl),
    __SIGNETMAIL_DEV_AUTH__: JSON.stringify(devAuth),
  },
};

async function copyStatic() {
  await mkdir(dist, { recursive: true });
  await cp(path.join(root, "assets"), path.join(dist, "assets"), { recursive: true });
  for (const file of ["src/taskpane/taskpane.html", "src/taskpane/taskpane.css", "src/commands/commands.html"]) {
    await cp(path.join(root, file), path.join(dist, path.basename(file)));
  }

  const manifest = await readFile(path.join(root, "manifest.xml"), "utf8");
  await writeFile(path.join(dist, "manifest.xml"), manifest.replaceAll("{{ADDIN_URL}}", addinUrl));
}

await rm(dist, { recursive: true, force: true });
await copyStatic();

if (watch) {
  const ctx = await context(options);
  await ctx.watch();
  console.log(`Opazujem spremembe … add-in: ${addinUrl}, API: ${apiUrl}, devAuth: ${devAuth}`);
} else {
  await build(options);
  console.log(`dist/ pripravljen · add-in: ${addinUrl} · API: ${apiUrl} · devAuth: ${devAuth}`);
}
