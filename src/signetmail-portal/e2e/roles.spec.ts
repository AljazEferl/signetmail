import { expect, test, type Page } from "@playwright/test";

const NAME = "Marketing pasica e2e";
const owner = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };
const editor = { "X-SignetMail-Dev-User": "marko.kranjc@primer.si" };

let grantId: string | null = null;

test.afterEach(async ({ request }) => {
  const list = (await (await request.get("/api/portal/campaigns", { headers: owner })).json()) as { id: string; name: string }[];
  for (const c of list.filter((x) => x.name === NAME)) await request.delete(`/api/portal/campaigns/${c.id}`, { headers: owner });
  if (grantId) await request.delete(`/api/portal/access/${grantId}`, { headers: owner });
  grantId = null;
});

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

test("vloge: urednik pripravi kampanjo, admin jo potrdi; razpredelnica pravic je vidna", async ({ page, request }) => {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));

  const orgs = (await (await request.get("/api/portal/organizations", { headers: owner })).json()) as { id: string; parentId: string | null }[];
  const root = orgs.find((o) => o.parentId === null)!.id;
  const grant = await request.post("/api/portal/access", {
    headers: owner,
    data: { principal: "marko.kranjc@primer.si", role: "Editor", scopeType: "Organization", scopeId: root },
  });
  grantId = ((await grant.json()) as { id: string }).id;

  // Urednik pripravi kampanjo prek API-ja (v brskalniku je prijavljena Ana).
  const created = await request.post(`/api/portal/organizations/${root}/campaigns`, {
    headers: editor,
    data: { name: NAME, bannerUrl: "https://primer.si/b.png", targetUrl: "https://primer.si/", altText: "Akcija", upnSuffix: "nihce@primer.si" },
  });
  expect(created.status()).toBe(201);

  await login(page);
  await page.getByRole("link", { name: "Kampanje" }).click();
  const row = page.getByRole("row").filter({ hasText: NAME });
  await expect(row.getByText("Čaka na potrditev").first()).toBeVisible();
  await page.screenshot({ path: "e2e/screenshots/15-kampanja-caka.png" });
  await row.getByRole("button", { name: "Potrdi" }).click();
  await expect(row.getByText("Teče")).toBeVisible();

  await page.getByRole("link", { name: "Dostopi" }).click();
  const matrix = page.getByRole("table", { name: "Kaj lahko posamezna vloga" });
  await expect(matrix).toBeVisible();
  await expect(matrix.getByRole("row").filter({ hasText: "Objava in izklop podpisov" }).getByRole("cell", { name: "da" })).toHaveCount(2);
  await page.screenshot({ path: "e2e/screenshots/16-vloge.png" });

  expect(errors).toEqual([]);
});
