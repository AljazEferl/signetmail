import { expect, test } from "@playwright/test";

test("licenca: vgrajeni preizkus je viden na strani Licenca in v opozorilnem traku", async ({ page }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));

  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();

  // Opozorilni trak ob preizkusu.
  await expect(page.getByText(/^Preizkus: še \d+ dni/)).toBeVisible();

  await page.getByRole("link", { name: "Licenca", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Licenca" })).toBeVisible();
  await expect(page.getByText("Aktivna", { exact: true })).toBeVisible();
  await expect(page.getByText(/Vgrajeni 30-dnevni preizkus/)).toBeVisible();
  await expect(page.getByText(/od 50/)).toBeVisible();
  // Lastnik sme vnesti ključ.
  await expect(page.getByLabel("Licenčni ključ")).toBeEnabled();
  await page.screenshot({ path: "e2e/screenshots/11-license.png" });
  expect(errors).toEqual([]);
});
