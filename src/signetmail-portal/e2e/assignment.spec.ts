import { expect, test, type Page } from "@playwright/test";

const headers = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };
const MARKETING = "00000000-0000-0000-0000-00000000a002";

type Rule = { id: string; templateName: string; groups: { id: string; name: string }[]; people: string[] };

// Pospravi pravila iz testa tudi po neuspelem zagonu.
test.afterEach(async ({ request }) => {
  const rules = (await (await request.get("/api/portal/rules", { headers })).json()) as Rule[];
  for (const rule of rules.filter((r) => r.groups.some((g) => g.id === MARKETING) || r.people.includes("e2e.oseba@primer.si"))) {
    await request.delete(`/api/portal/rules/${rule.id}`, { headers });
  }
});

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

test("dodelitev: pravilo za skupino in osebo, nato dodelitev iz urejevalnika podpisa", async ({ page, request }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);
  await page.getByRole("link", { name: "Pravila" }).click();

  await page.getByRole("button", { name: "Novo pravilo" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("combobox", { name: /^Podpis/ }).selectOption({ label: "default" });
  await dialog.getByRole("tab", { name: "Skupine in osebe" }).click();

  // Skupina iz imenika
  await dialog.getByPlaceholder("Išči skupine …").click();
  await dialog.getByPlaceholder("Išči skupine …").fill("market");
  await page.getByRole("option", { name: "Marketing" }).click();
  await expect(dialog.getByText("Marketing").first()).toBeVisible();

  // Oseba
  await dialog.getByPlaceholder("Išči osebe ali vpiši e-pošto …").fill("e2e.oseba@primer.si");
  await dialog.getByRole("button", { name: "Dodaj" }).click();
  await expect(dialog.getByText("e2e.oseba@primer.si")).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/12-dodelitev.png" });
  await dialog.getByRole("button", { name: "Shrani" }).click();

  const row = page.getByRole("row").filter({ hasText: "skupina: Marketing" });
  await expect(row).toBeVisible();
  await expect(row.getByText(/osebe: e2e.oseba@primer.si/)).toBeVisible();

  const rules = (await (await request.get("/api/portal/rules", { headers })).json()) as Rule[];
  const saved = rules.find((r) => r.groups.some((g) => g.id === MARKETING))!;
  expect(saved.people).toEqual(["e2e.oseba@primer.si"]);

  // Odstranitev skupine in ponovno shranjevanje
  await row.getByRole("button", { name: "Uredi" }).click();
  await dialog.getByRole("button", { name: "Odstrani Marketing" }).click();
  await dialog.getByRole("button", { name: "Shrani" }).click();
  await expect(page.getByRole("row").filter({ hasText: "skupina: Marketing" })).toHaveCount(0);

  // Iz urejevalnika podpisa: panel "Kdo dobi ta podpis" in povezava na novo pravilo z izbranim podpisom
  const orgs = (await (await request.get("/api/portal/organizations", { headers })).json()) as { id: string; parentId: string | null }[];
  const root = orgs.find((o) => o.parentId === null)!.id;
  const templates = (await (await request.get(`/api/portal/organizations/${root}/templates`, { headers })).json()) as { id: string; slug: string }[];
  const templateId = templates.find((t) => t.slug === "default")!.id;
  await page.evaluate((id) => {
    history.pushState({}, "", `/portal/templates/${id}`);
    dispatchEvent(new PopStateEvent("popstate"));
  }, templateId);
  await expect(page.getByText("Kdo dobi ta podpis")).toBeVisible();
  await page.getByRole("button", { name: "Dodeli skupinam ali osebam …" }).click();
  await expect(page.getByRole("dialog").getByRole("combobox", { name: /^Podpis/ })).toHaveValue(templateId);
  expect(errors).toEqual([]);
});
