import { expect, test, type Page } from "@playwright/test";

const SLUG = "uvoz-e2e";
const headers = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };

test.afterEach(async ({ request }) => {
  const orgs = (await (await request.get("/api/portal/organizations", { headers })).json()) as { id: string }[];
  for (const org of orgs) {
    const templates = (await (await request.get(`/api/portal/organizations/${org.id}/templates`, { headers })).json()) as {
      id: string;
      slug: string;
    }[];
    for (const tpl of templates.filter((t) => t.slug === SLUG)) {
      await request.delete(`/api/portal/templates/${tpl.id}`, { headers });
    }
  }
});

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

test("uvoz: prilepljen podpis postane osnutek s spremenljivkami, nevarna vsebina je odstranjena", async ({ page }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);

  await page.getByRole("button", { name: "Uvozi obstoječ podpis" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Podpis", { exact: true }).fill(
    `<div><b>Ana Novak</b><br>Vodja informatike<br>Primer d.o.o.<br>M: +386 41 123 456<br>` +
      `<a href="mailto:ana.novak@primer.si">ana.novak@primer.si</a><script>alert(1)</script></div>`,
  );
  await dialog.getByRole("button", { name: "Pretvori" }).click();

  await expect(dialog.getByText("Nadomeščeno s spremenljivkami")).toBeVisible();
  await expect(dialog.getByText("user.displayName").first()).toBeVisible();
  await expect(dialog.getByText(/Odstranjeno zaradi varnosti/)).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/12-uvoz.png" });

  await dialog.getByLabel("Ime novega podpisa").fill("Uvožen podpis");
  await dialog.getByLabel("Slug").fill(SLUG);
  await dialog.getByRole("button", { name: "Ustvari osnutek" }).click();

  await expect(page.getByText("Osnutek ustvarjen").first()).toBeVisible();
  expect(errors).toEqual([]);
});
