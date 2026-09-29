import { expect, test, type Page } from "@playwright/test";
import { mkdirSync } from "node:fs";

// Posnetki zaslona vsakega koraka (CI jih shrani, da je mogoče pregledati tudi videz).
const shots = "e2e/screenshots";
mkdirSync(shots, { recursive: true });
const snap = (page: Page, name: string) => page.screenshot({ path: `${shots}/${name}.png` });

const unique = Date.now().toString(36);
const templateName = `E2E podpis ${unique}`;

test("upravljanje podpisa od prijave do revizijske sledi", async ({ page }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));

  // 1. Razvojna prijava kot lastnik (appsettings.Development.json).
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
  await expect(page.getByText("default", { exact: true }).first()).toBeVisible();
  await snap(page, "01-podpisi");

  // 2. Nov podpis v korenski organizaciji.
  await page.getByRole("button", { name: "Nov podpis" }).click();
  await page.getByRole("dialog").getByRole("textbox", { name: /^Ime/ }).fill(templateName);
  await page.getByRole("dialog").getByRole("button", { name: "Ustvari" }).click();
  await expect(page.getByRole("heading", { name: templateName })).toBeVisible();

  // 3. Urejanje s predogledom v živo (še neshranjeno).
  const html = page.getByRole("textbox", { name: "Nov mail · HTML" });
  await html.fill("<b>E2E {{ user.displayName }}</b> · {{ org.name }}");
  const preview = page.frameLocator('iframe[title="Predogled podpisa"]').locator("body");
  await expect(preview).toContainText("E2E Ana Novak · Primer d.o.o.");
  await snap(page, "02-urejevalnik");

  // 4. Shrani in objavi.
  await page.getByRole("button", { name: "Shrani osnutek" }).click();
  await expect(page.getByText("Osnutek shranjen").first()).toBeVisible();
  await page.getByRole("button", { name: "Objavi" }).click();
  await page.getByRole("dialog").getByRole("textbox").fill("Prva objava iz testa");
  await page.getByRole("dialog").getByRole("button", { name: "Objavi" }).click();
  await expect(page.getByText("Objavljen · v1")).toBeVisible();
  await expect(page.getByText("Prva objava iz testa").first()).toBeVisible();
  await snap(page, "03-objavljeno");

  // 5. Pravilo samo za Marka, z najvišjo prioriteto.
  await page.getByRole("link", { name: "Pravila" }).click();
  await page.getByRole("button", { name: "Novo pravilo" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("combobox", { name: /^Podpis/ }).selectOption({ label: templateName });
  await dialog.getByLabel("E-pošta se konča z").fill("marko.kranjc@primer.si");
  await dialog.getByRole("spinbutton").fill("1");
  await dialog.getByRole("spinbutton").press("Tab");
  await dialog.getByRole("button", { name: "Shrani" }).click();
  await expect(page.getByRole("cell", { name: "e-pošta konča z marko.kranjc@primer.si" })).toBeVisible();
  await snap(page, "04-pravila");

  // 6. Kdo dobi kateri podpis: Marko dobi novi podpis s svojim imenom.
  await page.getByRole("link", { name: "Kdo dobi kateri podpis" }).click();
  const person = page.getByRole("combobox");
  await person.fill("marko");
  await page.getByRole("option", { name: /marko\.kranjc@primer\.si/ }).click();
  await page.getByRole("button", { name: "Preveri" }).click();
  await expect(page.getByText(templateName)).toBeVisible();
  await expect(page.frameLocator("iframe").locator("body")).toContainText("E2E Marko Kranjc");
  await snap(page, "05-preverjanje");

  // 7. Dostop: Špela postane urednica na ravni sistema.
  await page.getByRole("link", { name: "Dostopi" }).click();
  await page.getByRole("combobox", { name: /^Oseba/ }).fill("spela");
  await page.getByRole("option", { name: /spela\.zupan@primer\.si/ }).click();
  await page.getByRole("button", { name: "Dodeli" }).click();
  // Izbrana iz imenika, zato je prikazano ime (UPN pod njim).
  await expect(page.getByRole("cell", { name: /Špela Žužek-Čeh/ })).toBeVisible();
  await snap(page, "06-dostopi");

  // 8. Revizijska sled vsebuje objavo z opombo.
  await page.getByRole("link", { name: "Revizijska sled" }).click();
  await expect(page.getByText(/Objavljena verzija 1 podpisa .*Prva objava iz testa/)).toBeVisible();
  await snap(page, "07-revizija");

  expect(errors).toEqual([]);
});

test("oseba brez vloge vidi sporočilo o dostopu", async ({ page }) => {
  await page.goto("/portal/");
  await page.evaluate(() => localStorage.setItem("signetmail.devUser", "nihce@primer.si"));
  await page.reload();
  await expect(page.getByText("Nimate dostopa")).toBeVisible();
  await snap(page, "08-brez-dostopa");
});
