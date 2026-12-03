import { expect, test, type Page } from "@playwright/test";
import { mkdirSync } from "node:fs";

// Posnetki zaslona za imenike programske opreme in stran. Test je pisan z angleškimi oznakami
// gumbov in naslovov, zato dela samo v angleščini (SHOTS_LANG je pripravljen za primer, da bi
// se oznake kdaj prevedle). Podatki so angleški (sample-users.en.json, Example Ltd), da v
// posnetkih ni slovenskih imen.
// Teče samo ročno: MARKETING=1 npx playwright test e2e/marketing.spec.ts (delovni tok .github/workflows/shots.yml).
test.skip(!process.env.MARKETING, "samo za posnetke zaslona (MARKETING=1)");

const lang = process.env.SHOTS_LANG === "sl" ? "sl" : "en";
const out = `e2e/marketing/${lang}`;
mkdirSync(`${out}/site`, { recursive: true });
// Izmišljene osebe za posnetke; angleški nabor je sample-users.en.json, slovenski sample-users.json.
const people = lang === "sl"
  ? { owner: "ana.novak@primer.si", ownerName: "Ana Novak", second: "marko.kranjc@primer.si", secondName: "Marko Kranjc", secondSearch: "marko", adminEmail: "admin@primer.si" }
  : { owner: "emma.clarke@example.com", ownerName: "Emma Clarke", second: "james.whitfield@example.com", secondName: "James Whitfield", secondSearch: "james", adminEmail: "admin@example.com" };

const headers = { "X-SignetMail-Dev-User": people.owner };

test.use({
  viewport: { width: 1280, height: 800 },
  deviceScaleFactor: 2,
  storageState: { cookies: [], origins: [{ origin: new URL(process.env.PORTAL_URL ?? "http://localhost:5180").origin, localStorage: [{ name: "signetmail.lang", value: lang }] }] },
});

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${out}/${name}.png` });
};

// Posnetki za predstavitveno stran: natanko 1200x750, svetla in temna različica,
// ker <picture> na strani ponudi temno sliko obiskovalcem s temno temo.
const siteShot = async (page: Page, name: string) => {
  const viewport = page.viewportSize();
  await page.setViewportSize({ width: 1200, height: 750 });

  for (const scheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: scheme });
    await page.waitForTimeout(600);
    await page.screenshot({ path: `${out}/site/${name}-${scheme}.png` });
  }

  await page.emulateMedia({ colorScheme: "light" });
  if (viewport) await page.setViewportSize(viewport);
};

test("posnetki zaslona za imenike", async ({ page, request }) => {
  test.setTimeout(180_000);

  // Google Workspace: stran pokaže stanje zadnjega potiskanja (v razvojnem okolju Google ni nastavljen).
  await page.route("**/api/portal/google", (route) =>
    route.fulfill({
      json: {
        configured: true, pushEnabled: true, adminEmail: people.adminEmail,
        lastRunUtc: new Date(Date.now() - 4 * 60_000).toISOString(),
        pushed: 3, unchanged: 41, skipped: 0, failed: 0, errors: [],
      },
    }),
  );

  await page.goto("/portal/");
  await page.getByLabel("Sign in as (UPN)").fill(people.owner);
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Signatures" })).toBeVisible();

  // 1. Nov podpis v oblikovalcu (postavitev Classic) in objava.
  const orgs = (await (await request.get("/api/portal/organizations", { headers })).json()) as { id: string; parentId: string | null }[];
  const root = orgs.find((o) => o.parentId === null)!.id;
  const created = await request.post(`/api/portal/organizations/${root}/templates`, { headers, data: { slug: "standard", name: "Standard signature" } });
  const { id } = (await created.json()) as { id: string };
  await page.evaluate((templateId) => {
    history.pushState({}, "", `/portal/templates/${templateId}`);
    dispatchEvent(new PopStateEvent("popstate"));
  }, id);
  await expect(page.getByRole("heading", { name: "Standard signature" })).toBeVisible();
  await page.getByRole("tab", { name: "Designer", exact: true }).click();
  await page.getByRole("button", { name: "Classic" }).first().click();
  const use = page.getByRole("button", { name: "Use this layout" });
  if (await use.isVisible().catch(() => false)) await use.click();
  const preview = page.frameLocator('iframe[title="Signature preview"]');
  await expect(preview.locator("body")).toContainText(people.ownerName);
  await shot(page, "01-designer");
  await siteShot(page, "editor");

  await page.getByRole("button", { name: "Publish", exact: true }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Publish" }).click();
  await expect(page.getByText(/Published — users/).first()).toBeVisible();
  await expect(page.getByText(/Published — users/)).toHaveCount(0, { timeout: 15_000 }); // obvestilo izgine

  // Pravilo: novi podpis za vse.
  const rule = await request.post(`/api/portal/organizations/${root}/rules`, { headers, data: { templateId: id, priority: 5, description: "Everyone" } });
  expect(rule.ok()).toBe(true);

  // 2. Seznam podpisov.
  await page.getByRole("link", { name: "Signatures" }).click();
  await expect(page.getByRole("heading", { name: "Signatures" })).toBeVisible();

  // Uvodni seznam korakov skrijemo: na predstavitveni strani izgleda kot nedokončana namestitev.
  // Izriše se šele, ko se naložijo podatki o napredku, zato nanj počakamo in preverimo, da je res izginil.
  const hideStart = page.getByRole("button", { name: "Hide getting started" });
  await hideStart.waitFor({ state: "visible", timeout: 15_000 });
  await hideStart.click();
  await expect(page.getByText("Getting started")).toHaveCount(0);
  await shot(page, "02-signatures");
  await siteShot(page, "sig");

  // 3. Pravila.
  await page.getByRole("link", { name: "Rules" }).click();
  await expect(page.getByRole("heading", { name: "Rules" })).toBeVisible();
  await shot(page, "03-rules");
  await siteShot(page, "rules");

  // 4. Kdo dobi kateri podpis — predogled za drugo osebo.
  await page.getByRole("link", { name: "Who gets which signature" }).click();
  const person = page.getByRole("main").getByRole("combobox");
  await person.fill(people.secondSearch);
  await page.getByRole("option", { name: people.second, exact: false }).click();
  await page.getByRole("button", { name: "Check" }).click();
  await expect(page.frameLocator("iframe").first().locator("body")).toContainText(people.secondName);
  await shot(page, "04-who-gets");

  // 5. Google Workspace.
  await page.evaluate(() => {
    history.pushState({}, "", "/portal/google");
    dispatchEvent(new PopStateEvent("popstate"));
  });
  await expect(page.getByRole("heading", { name: "Google Workspace" })).toBeVisible();
  await shot(page, "05-google-workspace");
});
