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
mkdirSync(out, { recursive: true });
const headers = { "X-SignetMail-Dev-User": lang === "sl" ? "ana.novak@primer.si" : "emma.clarke@example.com" };

test.use({
  viewport: { width: 1280, height: 800 },
  deviceScaleFactor: 2,
  storageState: { cookies: [], origins: [{ origin: new URL(process.env.PORTAL_URL ?? "http://localhost:5180").origin, localStorage: [{ name: "signetmail.lang", value: lang }] }] },
});

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${out}/${name}.png` });
};

test("posnetki zaslona za imenike", async ({ page, request }) => {
  test.setTimeout(180_000);

  // Google Workspace: stran pokaže stanje zadnjega potiskanja (v razvojnem okolju Google ni nastavljen).
  await page.route("**/api/portal/google", (route) =>
    route.fulfill({
      json: {
        configured: true, pushEnabled: true, adminEmail: "admin@primer.si",
        lastRunUtc: new Date(Date.now() - 4 * 60_000).toISOString(),
        pushed: 3, unchanged: 41, skipped: 0, failed: 0, errors: [],
      },
    }),
  );

  await page.goto("/portal/");
  await page.getByLabel("Sign in as (UPN)").fill(lang === "sl" ? "ana.novak@primer.si" : "emma.clarke@example.com");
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
  await expect(preview.locator("body")).toContainText("Ana Novak");
  await shot(page, "01-designer");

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
  await shot(page, "02-signatures");

  // 3. Pravila.
  await page.getByRole("link", { name: "Rules" }).click();
  await expect(page.getByRole("heading", { name: "Rules" })).toBeVisible();
  await shot(page, "03-rules");

  // 4. Kdo dobi kateri podpis — predogled za drugo osebo.
  await page.getByRole("link", { name: "Who gets which signature" }).click();
  const person = page.getByRole("main").getByRole("combobox");
  await person.fill("marko");
  await page.getByRole("option", { name: /marko\.kranjc@primer\.si/ }).click();
  await page.getByRole("button", { name: "Check" }).click();
  await expect(page.frameLocator("iframe").first().locator("body")).toContainText("Marko Kranjc");
  await shot(page, "04-who-gets");

  // 5. Google Workspace.
  await page.evaluate(() => {
    history.pushState({}, "", "/portal/google");
    dispatchEvent(new PopStateEvent("popstate"));
  });
  await expect(page.getByRole("heading", { name: "Google Workspace" })).toBeVisible();
  await shot(page, "05-google-workspace");
});
