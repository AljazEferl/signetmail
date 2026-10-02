import { expect, test, type Page } from "@playwright/test";

const NAME = "Jesenska akcija e2e";
const owner = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };
const marko = { "X-SignetMail-Dev-User": "marko.kranjc@primer.si" };
const browserAgent = "Mozilla/5.0 (X11; Linux x86_64) Firefox/130.0";

test.afterEach(async ({ request }) => {
  const list = (await (await request.get("/api/portal/campaigns", { headers: owner })).json()) as { id: string; name: string }[];
  for (const c of list.filter((x) => x.name === NAME)) await request.delete(`/api/portal/campaigns/${c.id}`, { headers: owner });
});

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

test("kampanja: pasica v podpisu, štetje vstavitev in klikov ter statistika brez osebnih podatkov", async ({ page, request }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);
  const origin = new URL(page.url()).origin;

  await page.getByRole("link", { name: "Kampanje" }).click();
  await expect(page.getByRole("heading", { name: "Kampanje" })).toBeVisible();
  await expect(page.getByText("Zasebnost:")).toBeVisible();

  await page.getByRole("button", { name: "Nova kampanja" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Ime kampanje").fill(NAME);
  await dialog.getByLabel("Slika pasice (naslov https)").fill(`${origin}/portal/favicon.svg`);
  await dialog.getByLabel("Nadomestno besedilo").fill("Jesenska akcija");
  await dialog.getByLabel("Kam vodi klik (naslov https)").fill("https://primer.si/akcija");
  await dialog.getByRole("tab", { name: "Po atributih" }).click();
  await dialog.getByLabel("E-pošta se konča z").fill("marko.kranjc@primer.si");
  await dialog.getByRole("button", { name: "Shrani" }).click();

  const row = page.getByRole("row").filter({ hasText: NAME });
  await expect(row.getByText("Teče")).toBeVisible();

  // Marko dobi pasico s sledilno povezavo, Ana ne.
  const sig = await (await request.get("/api/v1/signature", { headers: marko })).json();
  const id = /\/c\/([0-9a-f-]{36})/.exec(sig.html)?.[1];
  expect(id, "sledilna povezava v podpisu").toBeTruthy();
  expect((await (await request.get("/api/v1/signature", { headers: owner })).json()).html).not.toContain("/c/");

  // Klik človeka se prešteje in preusmeri z UTM oznakami; robot se preusmeri, a ne šteje.
  const click = await request.get(`/c/${id}`, { maxRedirects: 0, headers: { "User-Agent": browserAgent } });
  expect(click.status()).toBe(302);
  expect(click.headers()["location"]).toContain("utm_source=email-signature");
  await request.get(`/c/${id}`, { maxRedirects: 0, headers: { "User-Agent": "Mozilla/5.0 BingPreview/1.0b" } });

  // Števci se v bazo zapišejo vsakih nekaj sekund.
  await expect
    .poll(
      async () => {
        const list = (await (await request.get("/api/portal/campaigns", { headers: owner })).json()) as { name: string; served: number; clicks: number }[];
        const c = list.find((x) => x.name === NAME);
        return c ? `${c.served}/${c.clicks}` : "";
      },
      { timeout: 40_000, intervals: [1_000] },
    )
    .toBe("1/1");

  await page.reload();
  const updated = page.getByRole("row").filter({ hasText: NAME });
  await expect(updated.getByRole("cell", { name: "100 %" })).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/13-kampanje.png" });

  await updated.getByRole("button", { name: "Statistika" }).click();
  const stats = page.getByRole("dialog");
  await expect(stats.getByText("Vstavljeno v nova sporočila")).toBeVisible();
  await expect(stats.getByRole("img", { name: /Zadnjih 30 dni/ })).toBeVisible();
  await expect(stats.getByText(/Odprtij ne merimo/)).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/14-statistika-kampanje.png" });

  expect(errors).toEqual([]);
});
