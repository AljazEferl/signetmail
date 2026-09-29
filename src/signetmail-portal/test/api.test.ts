import { describe, expect, it, vi } from "vitest";
import { ApiError, PortalApi, errorMessage } from "../src/lib/api";
import type { AuthClient } from "../src/lib/auth";

const auth: AuthClient = {
  mode: "dev",
  account: { upn: "ana@primer.si", name: "Ana" },
  headers: async () => ({ "X-SignetMail-Dev-User": "ana@primer.si" }),
  signIn: async () => {},
  signOut: async () => {},
};

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

describe("PortalApi", () => {
  it("sends identity headers and JSON body", async () => {
    const fetchFn = vi.fn().mockResolvedValue(json({ id: "1" }, 201));
    const api = new PortalApi(auth, fetchFn);

    await api.createOrganization({ name: "Primer", slug: "acme", parentId: null });

    const [url, init] = fetchFn.mock.calls[0];
    expect(url).toBe("/api/portal/organizations");
    expect(init.method).toBe("POST");
    expect(init.headers["X-SignetMail-Dev-User"]).toBe("ana@primer.si");
    expect(init.headers["Content-Type"]).toBe("application/json");
    expect(JSON.parse(init.body)).toEqual({ name: "Primer", slug: "acme", parentId: null });
  });

  it("returns undefined for 204", async () => {
    const api = new PortalApi(auth, vi.fn().mockResolvedValue(new Response(null, { status: 204 })));

    await expect(api.deleteRule("r1")).resolves.toBeUndefined();
  });

  it("throws ApiError with the problem detail", async () => {
    const api = new PortalApi(auth, vi.fn().mockResolvedValue(json({ title: "Ni dovoljenja", detail: "Za urejanje potrebujete vlogo Editor." }, 403)));

    const error = await api.template("t1").catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(403);
    expect((error as Error).message).toBe("Za urejanje potrebujete vlogo Editor.");
  });

  it("builds access and audit query strings", async () => {
    const fetchFn = vi.fn().mockImplementation(async () => json([]));
    const api = new PortalApi(auth, fetchFn);

    await api.access("Template", "t1");
    await api.access("Global");
    await api.audit("org-1", 50);
    await api.directory("Špela Ž", 5);

    expect(fetchFn.mock.calls.map((c) => c[0])).toEqual([
      "/api/portal/access?scopeType=Template&scopeId=t1",
      "/api/portal/access?scopeType=Global",
      "/api/portal/audit?take=50&organizationId=org-1",
      "/api/portal/directory/users?q=%C5%A0pela%20%C5%BD&take=5",
    ]);
  });
});

describe("errorMessage", () => {
  it("falls back to friendly Slovenian messages", async () => {
    expect(await errorMessage(new Response("", { status: 401 }))).toMatch(/Prijava je potekla/);
    expect(await errorMessage(new Response("", { status: 403 }))).toMatch(/nimate dovoljenja/);
  });
});
