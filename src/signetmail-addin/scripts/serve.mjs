// Lokalni HTTPS strežnik za dist/ na https://localhost:3000.
// Outlook naloži add-in samo prek HTTPS z zaupanja vrednim certifikatom; office-addin-dev-certs
// ob prvem zagonu ustvari razvojni certifikat in ga (z vprašanjem) doda med zaupanja vredne.

import { getHttpsServerOptions } from "office-addin-dev-certs";
import { createReadStream } from "node:fs";
import { stat } from "node:fs/promises";
import https from "node:https";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "dist");
const port = Number(process.env.PORT ?? 3000);

const types = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".png": "image/png",
  ".xml": "application/xml; charset=utf-8",
  ".map": "application/json",
};

const server = https.createServer(await getHttpsServerOptions(), async (req, res) => {
  const url = new URL(req.url ?? "/", `https://localhost:${port}`);
  const file = path.normalize(path.join(root, decodeURIComponent(url.pathname)));

  // Brez izhoda iz dist/ (../..).
  if (!file.startsWith(root + path.sep)) {
    res.writeHead(403).end();
    return;
  }

  try {
    const info = await stat(file);
    if (!info.isFile()) throw new Error("ni datoteka");
    res.writeHead(200, {
      "Content-Type": types[path.extname(file)] ?? "application/octet-stream",
      "Cache-Control": "no-store",
    });
    createReadStream(file).pipe(res);
  } catch {
    res.writeHead(404, { "Content-Type": "text/plain; charset=utf-8" }).end("Ni najdeno");
  }
});

server.listen(port, () => {
  console.log(`SignetMail add-in: https://localhost:${port}/taskpane.html`);
  console.log(`Manifest za sideload: ${path.join(root, "manifest.xml")}`);
});
