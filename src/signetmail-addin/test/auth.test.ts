import { describe, expect, it, vi } from "vitest";
import { acquireApiToken, AuthError, type TokenClient } from "../src/shared/auth";
import { loadRuntimeConfig, parseRuntimeConfig } from "../src/shared/runtimeConfig";
import { DEV_USER_HEADER, fetchSignatureForUser, type AddinConfig } from "../src/shared/signature";

const fallback: AddinConfig = { apiBaseUrl: "https://localhost:7180/", devAuth: true };
const auth = {
  clientId: "22222222-2222-2222-2222-222222222222",
  authority: "https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111",
  scope: "api://22222222-2222-2222-2222-222222222222/access_as_user",
};

function client(silent: () => Promise<string>, popup: () => Promise<string> = () => Promise.reject(new Error("ni okna"))) {
  return {
    acquireTokenSilent: vi.fn(async () => ({ accessToken: await silent() })),
    acquireTokenPopup: vi.fn(async () => ({ accessToken: await popup() })),
  } satisfies TokenClient;
}

describe("parseRuntimeConfig", () => {
  it("takes values from config.json", () => {
    const config = parseRuntimeConfig({ apiBaseUrl: "https://app.signetmail.si/", devAuth: false, auth }, fallback);
    expect(config).toEqual({ apiBaseUrl: "https://app.signetmail.si/", devAuth: false, auth });
  });

  it("falls back to build values and ignores incomplete auth", () => {
    const config = parseRuntimeConfig({ apiBaseUrl: "", auth: { clientId: "x" } }, fallback);
    expect(config).toEqual(fallback);
  });

  it("survives garbage", () => {
    expect(parseRuntimeConfig("nope", fallback)).toEqual(fallback);
    expect(parseRuntimeConfig(null, fallback)).toEqual(fallback);
  });
});

describe("loadRuntimeConfig", () => {
  it("reads config.json", async () => {
    const fetchFn = vi.fn().mockResolvedValue(new Response(JSON.stringify({ devAuth: false, auth })));
    const config = await loadRuntimeConfig(fetchFn, "config.json", fallback);
    expect(fetchFn).toHaveBeenCalledWith("config.json", expect.anything());
    expect(config.auth).toEqual(auth);
    expect(config.devAuth).toBe(false);
  });

  it("keeps build values when the file is missing or the network fails", async () => {
    expect(await loadRuntimeConfig(vi.fn().mockResolvedValue(new Response("", { status: 404 })), "config.json", fallback)).toEqual(fallback);
    expect(await loadRuntimeConfig(vi.fn().mockRejectedValue(new TypeError("offline")), "config.json", fallback)).toEqual(fallback);
  });
});

describe("acquireApiToken", () => {
  it("uses the silent token when available", async () => {
    const c = client(async () => "silent-token");
    expect(await acquireApiToken(c, auth.scope, true)).toBe("silent-token");
    expect(c.acquireTokenSilent).toHaveBeenCalledWith({ scopes: [auth.scope] });
    expect(c.acquireTokenPopup).not.toHaveBeenCalled();
  });

  it("never opens a popup when not interactive (automatic insert on new mail)", async () => {
    const c = client(() => Promise.reject(new Error("interaction_required")), async () => "popup-token");
    await expect(acquireApiToken(c, auth.scope, false)).rejects.toBeInstanceOf(AuthError);
    expect(c.acquireTokenPopup).not.toHaveBeenCalled();
  });

  it("falls back to the popup in the task pane", async () => {
    const c = client(() => Promise.reject(new Error("interaction_required")), async () => "popup-token");
    expect(await acquireApiToken(c, auth.scope, true)).toBe("popup-token");
  });

  it("reports when both fail", async () => {
    const c = client(() => Promise.reject(new Error("a")), () => Promise.reject(new Error("user_cancelled")));
    await expect(acquireApiToken(c, auth.scope, true)).rejects.toThrow(/user_cancelled/);
  });
});

describe("fetchSignatureForUser", () => {
  const body = { templateId: "default", kind: "New", html: "<b>x</b>", text: "x", hash: "abc" };
  const ok = () => vi.fn().mockResolvedValue(new Response(JSON.stringify(body), { status: 200 }));

  it("sends the Entra token", async () => {
    const fetchFn = ok();
    await fetchSignatureForUser(fetchFn, { ...fallback, devAuth: false }, "a@signetmail.si", "new", async () => "tok");
    expect(fetchFn.mock.calls[0][1].headers.Authorization).toBe("Bearer tok");
  });

  it("in production a token failure is an error (so the cached signature is used)", async () => {
    const fetchFn = ok();
    await expect(
      fetchSignatureForUser(fetchFn, { ...fallback, devAuth: false }, "a@signetmail.si", "new", () => Promise.reject(new AuthError("x"))),
    ).rejects.toBeInstanceOf(AuthError);
    expect(fetchFn).not.toHaveBeenCalled();
  });

  it("in development falls back to the dev header", async () => {
    const fetchFn = ok();
    await fetchSignatureForUser(fetchFn, fallback, "ana@primer.si", "new", () => Promise.reject(new AuthError("x")));
    expect(fetchFn.mock.calls[0][1].headers[DEV_USER_HEADER]).toBe("ana@primer.si");
  });
});
