import { describe, expect, it, vi } from "vitest";
import {
  buildSignatureUrl,
  DEV_USER_HEADER,
  fetchSignature,
  fitsInCache,
  kindFromComposeType,
  MAX_CACHE_BYTES,
  parseCache,
  resolveSignature,
  SignatureApiError,
  SIGNATURE_HEADER,
  signatureHeaderValue,
  type AddinConfig,
  type RenderedSignature,
} from "../src/shared/signature";

const config: AddinConfig = { apiBaseUrl: "https://localhost:7180/", devAuth: true };

const signature: RenderedSignature = {
  templateId: "default",
  kind: "New",
  html: "<table><tr><td>Ana Novak</td></tr></table>",
  text: "Ana Novak",
  hash: "5c2c163350483afe",
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}

describe("kindFromComposeType", () => {
  it.each([
    ["newMail", "new"],
    ["reply", "reply"],
    ["forward", "reply"],
    [undefined, "new"],
    ["neznano", "new"],
  ])("%s → %s", (composeType, expected) => {
    expect(kindFromComposeType(composeType)).toBe(expected);
  });
});

describe("buildSignatureUrl", () => {
  it("works with and without trailing slash", () => {
    expect(buildSignatureUrl("https://api.local/", "new")).toBe("https://api.local/api/v1/signature?kind=new&images=embed");
    expect(buildSignatureUrl("https://api.local", "reply")).toBe("https://api.local/api/v1/signature?kind=reply&images=embed");
  });

  it("keeps a path prefix", () => {
    expect(buildSignatureUrl("https://host/signetmail", "new")).toBe("https://host/signetmail/api/v1/signature?kind=new&images=embed");
  });
});

describe("fetchSignature", () => {
  it("sends the dev header with the user's e-mail in dev mode", async () => {
    const fetchFn = vi.fn().mockResolvedValue(jsonResponse(signature));

    const result = await fetchSignature(fetchFn, config, "ana.novak@primer.si", "new");

    expect(result.hash).toBe(signature.hash);
    const [url, init] = fetchFn.mock.calls[0];
    expect(url).toBe("https://localhost:7180/api/v1/signature?kind=new&images=embed");
    expect(init.headers[DEV_USER_HEADER]).toBe("ana.novak@primer.si");
    expect(init.headers.Authorization).toBeUndefined();
  });

  it("prefers a bearer token over the dev header", async () => {
    const fetchFn = vi.fn().mockResolvedValue(jsonResponse(signature));

    await fetchSignature(fetchFn, config, "ana@primer.si", "reply", "token-123");

    const init = fetchFn.mock.calls[0][1];
    expect(init.headers.Authorization).toBe("Bearer token-123");
    expect(init.headers[DEV_USER_HEADER]).toBeUndefined();
  });

  it("sends no identity when dev auth is off and there is no token", async () => {
    const fetchFn = vi.fn().mockResolvedValue(jsonResponse(signature));

    await fetchSignature(fetchFn, { ...config, devAuth: false }, "ana@primer.si", "new");

    const init = fetchFn.mock.calls[0][1];
    expect(Object.keys(init.headers)).toEqual(["Accept", "X-SignetMail-Client"]);
  });

  it("surfaces the problem detail from the API", async () => {
    const fetchFn = vi.fn().mockResolvedValue(
      jsonResponse({ title: "Not Found", detail: "Prijavljenega uporabnika ni v imeniku." }, 404),
    );

    const error = await fetchSignature(fetchFn, config, "x@y.si", "new").catch((e: unknown) => e);

    expect(error).toBeInstanceOf(SignatureApiError);
    expect((error as SignatureApiError).status).toBe(404);
    expect((error as Error).message).toContain("Prijavljenega uporabnika ni v imeniku.");
  });

  it("wraps network errors", async () => {
    const fetchFn = vi.fn().mockRejectedValue(new TypeError("Failed to fetch"));

    await expect(fetchSignature(fetchFn, config, "x@y.si", "new")).rejects.toThrow(/API ni dosegljiv.*Failed to fetch/);
  });

  it("rejects a response without html or hash", async () => {
    const fetchFn = vi.fn().mockResolvedValue(jsonResponse({ templateId: "x" }));

    await expect(fetchSignature(fetchFn, config, "x@y.si", "new")).rejects.toThrow(/nepričakovan odgovor/);
  });
});

describe("cache", () => {
  it("parses only valid entries", () => {
    expect(parseCache(undefined)).toEqual({});
    expect(parseCache("nesmisel")).toEqual({});
    expect(parseCache({ new: { html: "<b>x</b>", hash: "h" }, reply: { html: 5 } })).toEqual({
      new: { html: "<b>x</b>", hash: "h" },
    });
  });

  it("rejects caches that exceed the roaming settings limit", () => {
    expect(fitsInCache({ new: { html: "<b>x</b>", hash: "h" } })).toBe(true);
    expect(fitsInCache({ new: { html: "x".repeat(MAX_CACHE_BYTES), hash: "h" } })).toBe(false);
  });
});

describe("resolveSignature", () => {
  it("uses the API result and updates the cache", async () => {
    const { signature: resolved, cache } = await resolveSignature(async () => signature, {}, "new");

    expect(resolved).toEqual({ html: signature.html, hash: signature.hash, fromCache: false });
    expect(cache.new).toEqual({ html: signature.html, hash: signature.hash });
  });

  it("falls back to the cached signature when the API fails", async () => {
    const cached = { reply: { html: "<i>shranjen</i>", hash: "old" } };

    const { signature: resolved, cache } = await resolveSignature(
      async () => {
        throw new SignatureApiError("API ni dosegljiv");
      },
      cached,
      "reply",
    );

    expect(resolved.fromCache).toBe(true);
    expect(resolved.html).toBe("<i>shranjen</i>");
    expect(resolved.error).toBe("API ni dosegljiv");
    expect(cache).toBe(cached);
  });

  it("rethrows when there is nothing cached for that kind", async () => {
    await expect(
      resolveSignature(
        async () => {
          throw new SignatureApiError("API ni dosegljiv");
        },
        { reply: { html: "x", hash: "y" } },
        "new",
      ),
    ).rejects.toThrow("API ni dosegljiv");
  });
});

describe("signature header", () => {
  it("is named X-SignetMail", () => {
    expect(SIGNATURE_HEADER).toBe("X-SignetMail");
  });

  it("contains kind and hash", () => {
    expect(signatureHeaderValue("new", "5c2c163350483afe")).toBe("new; 5c2c163350483afe");
    expect(signatureHeaderValue("reply", "abc")).toBe("reply; abc");
  });

  it("never contains characters that could break a MIME header", () => {
    expect(signatureHeaderValue("new", "ab\r\nBcc: x@y.si")).toBe("new; abBccxysi");
    expect(signatureHeaderValue("new", "")).toBe("new; unknown");
  });
});

describe("embedded images", () => {
  it("passes the embedded version through only for a fresh signature", async () => {
    const fresh = { ...signature, embeddedHtml: "<img src=\"cid:a.png\">", images: [{ contentId: "a.png", contentType: "image/png", base64: "AAAA" }] };
    const { signature: resolved, cache } = await resolveSignature(async () => fresh, {}, "new");

    expect(resolved.embeddedHtml).toBe(fresh.embeddedHtml);
    expect(resolved.images).toHaveLength(1);
    expect(cache.new).toEqual({ html: signature.html, hash: signature.hash });
  });
});
