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

    await api.createOrganization({ name: "Acme", slug: "acme", parentId: null });

    const [url, init] = fetchFn.mock.calls[0];
    expect(url).toBe("/api/portal/organizations");
    expect(init.method).toBe("POST");
    expect(init.headers["X-SignetMail-Dev-User"]).toBe("ana@primer.si");
    expect(init.headers["Content-Type"]).toBe("application/json");
    expect(JSON.parse(init.body)).toEqual({ name: "Acme", slug: "acme", parentId: null });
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
  it("falls back to friendly messages in the chosen language", async () => {
    expect(await errorMessage(new Response("", { status: 401 }))).toMatch(/sign-in has expired/);
    expect(await errorMessage(new Response("", { status: 403 }))).toMatch(/do not have permission/);
    expect(await errorMessage(new Response("", { status: 429 }))).toMatch(/Too many requests/);
  });
});

describe("PortalApi.uploadLogo", () => {
  const auth = { headers: async () => ({ "X-SignetMail-Dev-User": "ana.novak@primer.si" }) } as never;

  it("sends the image itself as the body with its own content type", async () => {
    const fetchFn = vi.fn().mockResolvedValue(new Response(JSON.stringify({ url: "https://app.signetmail.si/uploads/x.png" })));
    const file = new Blob([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], { type: "image/png" });

    const result = await new PortalApi(auth, fetchFn).uploadLogo("org-1", file);

    expect(result.url).toBe("https://app.signetmail.si/uploads/x.png");
    const [url, init] = fetchFn.mock.calls[0];
    expect(url).toBe("/api/portal/organizations/org-1/logo");
    expect(init.method).toBe("POST");
    expect(init.body).toBe(file);
    expect(init.headers["Content-Type"]).toBe("image/png");
    expect(init.headers["X-SignetMail-Dev-User"]).toBe("ana.novak@primer.si");
  });

  it("shows the server's message when the image is rejected", async () => {
    const fetchFn = vi.fn().mockResolvedValue(new Response(JSON.stringify({ detail: "Podprti so samo PNG, JPEG in GIF." }), { status: 415 }));

    await expect(new PortalApi(auth, fetchFn).uploadLogo("org-1", new Blob(["x"], { type: "image/png" }))).rejects.toThrow("Podprti so samo PNG, JPEG in GIF.");
  });
});
