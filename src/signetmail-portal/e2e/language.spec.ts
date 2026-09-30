import { expect, test } from "@playwright/test";

// Brez vnaprej izbranega jezika: portal se odpre v angleščini.
test.use({ storageState: { cookies: [], origins: [] } });

test("portal je privzeto v angleščini, jezik se da zamenjati in si ga zapomni", async ({ page }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));

  await page.goto("/portal/");
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page.getByText("Manage e-mail signatures for all your organizations in one place.")).toBeVisible();
  await page.getByLabel("Sign in as (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Sign in" }).click();

  await expect(page.getByRole("heading", { name: "Signatures" })).toBeVisible();
  for (const name of ["Rules", "Who gets which signature", "Organizations", "Access", "Audit log"]) {
    await expect(page.getByRole("link", { name })).toBeVisible();
  }
  await page.screenshot({ path: "e2e/screenshots/10-english.png" });

  // Zamenjava jezika v stranski vrstici.
  await page.getByLabel("Language").selectOption("sl");
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Revizijska sled" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("lang", "sl");

  // Izbira ostane po osvežitvi.
  await page.reload();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
  await page.getByLabel("Jezik").selectOption("en");
  await expect(page.getByRole("heading", { name: "Signatures" })).toBeVisible();

  // Tudi strani z vsebino so prevedene (ne samo navigacija).
  await page.getByRole("link", { name: "Access" }).click();
  await expect(page.getByRole("heading", { name: "Access" })).toBeVisible();
  await page.getByRole("link", { name: "Audit log" }).click();
  await expect(page.getByRole("heading", { name: "Audit log" })).toBeVisible();
  expect(errors).toEqual([]);
});
