import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { expect, it } from "vitest";
import { defaultDesign, FIELD_KEYS, generateDesign, LAYOUTS, type FieldKey } from "../src/lib/designer";

/**
 * Predloge iz oblikovalca preveri tudi strežnik (pravi Liquid, SignetMail.Core.Tests/DesignerTemplateTests).
 * Ta test skrbi, da je fikstura enaka trenutnemu generatorju. Posodobitev: UPDATE_FIXTURES=1 npx vitest run test/designerFixture.test.ts
 */
const FIXTURE = resolve(__dirname, "../../../tests/SignetMail.Core.Tests/Fixtures/designer-templates.json");

function build(): string {
  const org = { accentColor: "#123456", logoUrl: "https://cdn.example/logo.png", linkedinUrl: "https://linkedin.example/acme", disclaimer: "x" };
  const all = Object.fromEntries(FIELD_KEYS.map((k) => [k, true])) as Record<FieldKey, boolean>;
  const items = LAYOUTS.flatMap((layout) =>
    (["badges", "text"] as const).map((social) => ({
      name: `${layout}-${social}`,
      ...generateDesign({
        ...defaultDesign(org, "sl", layout),
        social,
        show: all,
        ctaText: "Rezervirajte sestanek",
        ctaUrl: "https://cal.example/acme",
        banner: "https://cdn.example/banner.png",
        bannerLink: "https://acme.example",
        disclaimer: true,
      }),
    })),
  );
  return `${JSON.stringify(items, null, 2)}\n`;
}

it("designer fixture for server-side rendering tests is up to date", () => {
  const current = build();
  if (process.env.UPDATE_FIXTURES || !existsSync(FIXTURE)) writeFileSync(FIXTURE, current);
  expect(readFileSync(FIXTURE, "utf8")).toBe(current);
});
