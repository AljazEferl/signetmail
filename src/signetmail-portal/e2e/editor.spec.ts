import { expect, test, type Page } from "@playwright/test";

const headers = { "X-SignetMail-Dev-User": "ana.novak@primer.si" };

async function login(page: Page) {
  await page.goto("/portal/");
  await page.getByLabel("Prijavi se kot (UPN)").fill("ana.novak@primer.si");
  await page.getByRole("button", { name: "Prijava" }).click();
  await expect(page.getByRole("heading", { name: "Podpisi" })).toBeVisible();
}

async function openNewTemplate(page: Page, request: import("@playwright/test").APIRequestContext, name: string) {
  const orgs = (await (await request.get("/api/portal/organizations", { headers })).json()) as { id: string; parentId: string | null }[];
  const root = orgs.find((o) => o.parentId === null)!.id;
  const slug = name.toLowerCase().replace(/[^a-z0-9]+/g, "-");
  const created = await request.post(`/api/portal/organizations/${root}/templates`, { headers, data: { slug, name } });
  const { id } = (await created.json()) as { id: string };
  await page.evaluate((templateId) => {
    history.pushState({}, "", `/portal/templates/${templateId}`);
    dispatchEvent(new PopStateEvent("popstate"));
  }, id);
  await expect(page.getByRole("heading", { name })).toBeVisible();
  return id;
}

test("urejevalnik: vizualno, HTML in CSS delujejo skupaj, predogled prenese CSS v slog", async ({ page, request }, testInfo) => {
  const name = `E2E urejevalnik ${Date.now().toString(36)}${testInfo.repeatEachIndex}`;
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);
  const id = await openNewTemplate(page, request, name);

  try {
    // 1. HTML z Liquidom in pogojnim delom ter razred iz zavihka CSS.
    await page.getByRole("tab", { name: "HTML", exact: true }).click();
    const code = page.getByRole("textbox", { name: "Nov mail · HTML" });
    await code.fill('<table><tr><td class="ime">{{ user.displayName }}</td></tr>{% if user.mobilePhone %}<tr><td>M {{ user.mobilePhone }}</td></tr>{% endif %}</table>');
    await page.getByRole("tab", { name: "CSS", exact: true }).click();
    await page.getByRole("textbox", { name: "Nov mail · HTML · CSS" }).fill(".ime { color: #cc0000; font-weight: bold; }");

    // Strežnik prenese pravilo v atribut style: barva velja v predogledu, ki nima bloka <style>.
    const preview = page.frameLocator('iframe[title="Predogled podpisa"]');
    await expect(preview.locator("td.ime")).toHaveText("Ana Novak");
    await expect(preview.locator("td.ime")).toHaveCSS("color", "rgb(204, 0, 0)");
    await expect(preview.locator("style")).toHaveCount(0);

    // 2. Vizualno: čipi za polja, krepko v izbranem besedilu; HTML ostane veljaven in obdrži Liquid.
    await page.getByRole("tab", { name: "Vizualno", exact: true }).click();
    const visual = page.frameLocator('iframe[title="Nov mail · HTML"]');
    // Polja kažejo prave vrednosti osebe iz predogleda, ime polja je v namigu.
    await expect(visual.locator(".sm-field").first()).toHaveText("Ana Novak");
    await expect(visual.locator(".sm-field").first()).toHaveAttribute("title", "user.displayName");
    await visual.locator("body").click();
    await page.keyboard.press("Control+End");
    await page.keyboard.type(" PS");
    await page.waitForTimeout(400);
    await page.getByRole("tab", { name: "HTML", exact: true }).click();
    const html = (await code.textContent()) ?? "";
    expect(html).toContain("{{ user.displayName }}");
    expect(html).toMatch(/\{% if user\.mobilePhone %\}\s*<tr>/);
    expect(html).toContain("{% endif %}");
    expect(html).toContain("PS");
    expect(html).not.toContain("sm-field");
    await page.screenshot({ path: "e2e/screenshots/15-urejevalnik-html.png" });

    // 3. Predogled: telefon, temno ozadje, v e-pošti, brez izbirnih polj (pogojni del izgine).
    await page.getByRole("button", { name: "Mobilni pogled", exact: true }).click();
    await page.getByRole("button", { name: "Možnosti prikaza" }).click();
    await page.getByRole("menuitemcheckbox", { name: "Temno ozadje" }).click();
    await page.getByRole("menuitemcheckbox", { name: "V e-pošti" }).click();
    await expect(preview.locator("body")).toContainText("Lep pozdrav");
    await expect(preview.locator("body")).toContainText("M +386");
    await page.getByRole("menuitemcheckbox", { name: "Skrij izbirna polja" }).click();
    await page.keyboard.press("Escape");
    await expect(preview.locator("body")).not.toContainText("M +386");
    const box = await page.locator('iframe[title="Predogled podpisa"]').boundingBox();
    expect(Math.round(box!.width)).toBe(360);
    await page.screenshot({ path: "e2e/screenshots/16-predogled.png" });

    // 4. Preverjanje združljivosti opozori na flex.
    await page.getByRole("tab", { name: "CSS", exact: true }).click();
    await page.getByRole("textbox", { name: "Nov mail · HTML · CSS" }).fill(".ime { display: flex; }");
    await expect(page.getByText(/CSS pravil \(flex, grid/)).toBeVisible();
    expect(errors).toEqual([]);
  } finally {
    await request.delete(`/api/portal/templates/${id}`, { headers });
  }
});

test("oblikovalec: postavitev, barva in podatki s kliki, objava", async ({ page, request }, testInfo) => {
  const name = `E2E oblikovalec ${Date.now().toString(36)}${testInfo.repeatEachIndex}`;
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  await login(page);
  const id = await openNewTemplate(page, request, name);

  try {
    await page.getByRole("tab", { name: "Oblikovalec", exact: true }).click();
    await expect(page.getByText("Za začetek izberi postavitev")).toBeVisible();
    await page.getByRole("button", { name: "Moderna" }).click();
    await page.getByRole("button", { name: "Uporabi postavitev" }).click();

    const preview = page.frameLocator('iframe[title="Predogled podpisa"]');
    await expect(preview.locator("body")).toContainText("Ana Novak");
    await page.getByRole("button", { name: "#7c3aed" }).click();
    await page.getByRole("button", { name: "Oddelek" }).click();
    await expect(preview.locator("body")).toContainText("Ana Novak");
    await expect.poll(async () => (await preview.locator("body").innerHTML()).includes("#7c3aed")).toBe(true);
    await page.screenshot({ path: "e2e/screenshots/17-oblikovalec.png", fullPage: true });

    // Objava shrani osnutek in objavi v enem koraku.
    await page.getByRole("button", { name: "Objavi", exact: true }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Objavi" }).click();
    await expect(page.getByText(/Objavljeno — uporabniki/).first()).toBeVisible();

    // Ob ponovnem odprtju je podpis spet v oblikovalcu z isto postavitvijo.
    await page.reload();
    await expect(page.getByRole("button", { name: "Moderna" })).toBeVisible();
    expect(errors).toEqual([]);
  } finally {
    await request.delete(`/api/portal/templates/${id}`, { headers });
  }
});
