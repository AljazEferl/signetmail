import { expect, test } from "@playwright/test";

test("licenca: načrt Community je viden na strani Licenca in v opozorilnem traku", async ({ page }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));

  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();

  // Community: brez opozorilnega traku in brez poteka.
  await expect(page.getByText(/^Preizkus: še \d+ dni/)).toHaveCount(0);

  await page.getByRole("link", { name: "Licenca", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Licenca" })).toBeVisible();
  await expect(page.getByText("Aktivna", { exact: true })).toBeVisible();
  await expect(page.getByText(/Community \(brezplačno\)/)).toBeVisible();
  await expect(page.getByText(/brez omejitve uporabnikov/).first()).toBeVisible();
  await expect(page.getByText(/\(neomejeno\)/)).toBeVisible();
  // Lastnik sme vnesti ključ.
  await expect(page.getByLabel("Licenčni ključ")).toBeEnabled();
  await page.screenshot({ path: "e2e/screenshots/11-license.png" });
  expect(errors).toEqual([]);
});
