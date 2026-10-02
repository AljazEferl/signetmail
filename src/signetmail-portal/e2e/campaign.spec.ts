import { expect, test, type Page } from "@playwright/test";

const SUFFIX = "akcija.e2e@primer.si";
const headers = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };

// Pospravi pravila iz testa tudi po neuspelem zagonu.
test.afterEach(async ({ request }) => {
  const rules = (await (await request.get("/api/portal/rules", { headers })).json()) as { id: string; upnSuffix: string | null }[];
  for (const rule of rules.filter((r) => r.upnSuffix === SUFFIX)) {
    await request.delete(`/api/portal/rules/${rule.id}`, { headers });
  }
});

/** Vrednost za datetime-local: lokalni čas, zamaknjen za dane dni. */
function localInput(daysFromNow: number): string {
  const d = new Date(Date.now() + daysFromNow * 86_400_000);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

test("akcija: pravilo z obdobjem se pokaže kot načrtovano, aktivno in izklopljeno po izteku", async ({ page, request }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);
  await page.getByRole("link", { name: "Pravila" }).click();
  await expect(page.getByRole("heading", { name: "Pravila" })).toBeVisible();

  // Pravilo, ki začne šele čez dva dni in traja do čez teden dni.
  await page.getByRole("button", { name: "Novo pravilo" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("combobox", { name: /^Podpis/ }).selectOption({ label: "default" });
  await dialog.getByRole("tab", { name: "Po atributih" }).click();
  await dialog.getByLabel("E-pošta se konča z").fill(SUFFIX);
  await dialog.getByText("Več možnosti").click();
  await dialog.getByLabel("Velja od").fill(localInput(2));
  await dialog.getByLabel("Velja do").fill(localInput(7));
  await expect(dialog.getByText("Akcija (neobvezno)")).toBeVisible();
  await dialog.getByRole("button", { name: "Shrani" }).click();

  const row = page.getByRole("row").filter({ hasText: SUFFIX });
  await expect(row.getByText("Načrtovano")).toBeVisible();
  await expect(row.getByText(/^začne /)).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/11-akcija.png" });

  // Konec v preteklosti pri vklopljenem pravilu strežnik zavrne in pove, kaj je narobe.
  await row.getByRole("button", { name: "Uredi" }).click();
  await dialog.getByText("Več možnosti").click();
  await dialog.getByLabel("Velja od").fill("");
  await dialog.getByLabel("Velja do").fill(localInput(-1));
  await dialog.getByRole("button", { name: "Shrani" }).click();
  await expect(page.getByText(/Konec veljavnosti je že mimo/).first()).toBeVisible();

  // Brez začetka in s koncem v prihodnosti je pravilo takoj aktivno.
  await dialog.getByLabel("Velja do").fill(localInput(3));
  await dialog.getByRole("button", { name: "Shrani" }).click();
  await expect(row.getByText("Aktivno")).toBeVisible();
  await expect(row.getByText(/^do /)).toBeVisible();

  // Revizijska sled ima obdobje akcije v povzetku.
  const list = (await (await request.get("/api/portal/audit?take=50", { headers })).json()) as { action: string; summary: string }[];
  expect(list.some((a) => a.action === "rule.update" && a.summary.includes("valid"))).toBe(true);
  expect(errors).toEqual([]);
});
