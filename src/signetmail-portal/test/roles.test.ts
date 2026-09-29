import { describe, expect, it } from "vitest";
import { ancestors, atLeast, buildTree, flattenTree, slugify } from "../src/lib/roles";
import type { Organization } from "../src/lib/types";

const org = (id: string, parentId: string | null, name = id): Organization => ({
  id,
  slug: id,
  name,
  parentId,
  fields: {},
  effectiveFields: {},
  role: "Viewer",
  templateCount: 0,
  updatedUtc: "2026-09-29T12:00:00Z",
});

describe("atLeast", () => {
  it("compares roles by level", () => {
    expect(atLeast("Admin", "Editor")).toBe(true);
    expect(atLeast("Editor", "Editor")).toBe(true);
    expect(atLeast("Viewer", "Editor")).toBe(false);
    expect(atLeast(undefined, "Viewer")).toBe(false);
    expect(atLeast("Owner", "Admin")).toBe(true);
  });
});

describe("buildTree", () => {
  const orgs = [org("acme", "group", "Primer"), org("group", null, "Skupina Primer"), org("beta", "group", "Beta"), org("hc", "acme", "HC"), org("orphan", "invisible", "Osirotela")];

  it("nests children, sorts by Slovenian name and keeps orgs without a visible parent as roots", () => {
    const roots = buildTree(orgs);

    expect(roots.map((r) => r.id)).toEqual(["orphan", "group"]);
    const hse = roots.find((r) => r.id === "group")!;
    expect(hse.children.map((c) => c.id)).toEqual(["acme", "beta"]);
    expect(hse.children[0].children[0].depth).toBe(2);
  });

  it("flattens depth-first", () => {
    expect(flattenTree(buildTree(orgs)).map((o) => o.id)).toEqual(["orphan", "group", "acme", "hc", "beta"]);
  });
});

describe("ancestors", () => {
  it("walks up to the root and survives cycles", () => {
    expect(ancestors([org("a", null), org("b", "a"), org("c", "b")], "c").map((o) => o.id)).toEqual(["c", "b", "a"]);
    expect(ancestors([org("x", "y"), org("y", "x")], "x").map((o) => o.id)).toEqual(["x", "y"]);
  });
});

describe("slugify", () => {
  it("makes URL-safe slugs from Slovenian names", () => {
    expect(slugify("Primer d.o.o.")).toBe("dravske-elektrarne-maribor");
    expect(slugify("  BETA – Šumeča d.o.o. ")).toBe("beta-sumeca-d-o-o");
    expect(slugify("Čiščenje & Žaga")).toBe("ciscenje-zaga");
  });
});
