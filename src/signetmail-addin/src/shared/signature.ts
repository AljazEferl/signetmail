/**
 * Čista logika add-ina (brez Office.js), zato jo lahko testiramo z vitest.
 */

export type SignatureKind = "new" | "reply";

/** Odgovor API-ja GET /api/v1/signature (JSON serializacija RenderedSignature). */
export interface RenderedSignature {
  templateId: string;
  kind: string;
  html: string;
  text: string;
  hash: string;
  /** HTML z vdelanimi slikami (cid:), če jih strežnik ponudi; html ostane rezerva. */
  embeddedHtml?: string | null;
  images?: SignatureImage[] | null;
}

/** Vdelana slika: contentId je ime priloge, na katero kaže cid: v embeddedHtml. */
export interface SignatureImage {
  contentId: string;
  contentType: string;
  base64: string;
}

export interface AddinConfig {
  /** Naslov SignetMail API-ja, npr. https://localhost:7180/ */
  apiBaseUrl: string;
  /**
   * SAMO razvoj: identiteto pošlje v glavi X-SignetMail-Dev-User (e-pošta iz Outlooka).
   * V produkciji se nadomesti z Entra žetonom (NAA).
   */
  devAuth: boolean;
}

export const DEV_USER_HEADER = "X-SignetMail-Dev-User";

/**
 * Glava, ki jo add-in doda poslanemu sporočilu, ko vstavi podpis.
 * Transportno pravilo v Exchangeu z izjemo za to glavo doda podpis samo sporočilom
 * brez nje (npr. poslanim s telefona), da nobeno sporočilo nima dveh podpisov.
 */
export const SIGNATURE_HEADER = "X-SignetMail";

/** Vrednost glave: vrsta in hash podpisa, npr. "new; 5c2c163350483afe" (za diagnostiko v sledenju sporočil). */
export function signatureHeaderValue(kind: SignatureKind, hash: string): string {
  const safeHash = hash.replace(/[^0-9a-zA-Z]/g, "").slice(0, 64) || "unknown";
  return `${kind}; ${safeHash}`;
}
export const CACHE_KEY = "signetmail.cache.v1";

/**
 * Nov mail dobi polni podpis, odgovor in posredovanje pa kratkega.
 * Vrednosti so Office.MailboxEnums.ComposeType ("newMail", "reply", "forward").
 */
export function kindFromComposeType(composeType: string | undefined): SignatureKind {
  return composeType === "reply" || composeType === "forward" ? "reply" : "new";
}

export function buildSignatureUrl(apiBaseUrl: string, kind: SignatureKind): string {
  const base = apiBaseUrl.endsWith("/") ? apiBaseUrl : `${apiBaseUrl}/`;
  return new URL(`api/v1/signature?kind=${kind}&images=embed`, base).toString();
}

export class SignatureApiError extends Error {
  constructor(
    message: string,
    readonly status?: number,
  ) {
    super(message);
    this.name = "SignatureApiError";
  }
}

export type FetchLike = (input: string, init?: RequestInit) => Promise<Response>;

export async function fetchSignature(
  fetchFn: FetchLike,
  config: AddinConfig,
  userEmail: string,
  kind: SignatureKind,
  accessToken?: string,
): Promise<RenderedSignature> {
  // X-SignetMail-Client: portal tako pokaže, kdo podpis dobiva prek add-ina (pregled uvedbe).
  const headers: Record<string, string> = { Accept: "application/json", "X-SignetMail-Client": "addin" };
  if (accessToken) {
    headers.Authorization = `Bearer ${accessToken}`;
  } else if (config.devAuth) {
    headers[DEV_USER_HEADER] = userEmail;
  }

  let response: Response;
  try {
    response = await fetchFn(buildSignatureUrl(config.apiBaseUrl, kind), { method: "GET", headers });
  } catch (error) {
    throw new SignatureApiError(`API ni dosegljiv (${config.apiBaseUrl}): ${describe(error)}`);
  }

  if (!response.ok) {
    const detail = await readProblemDetail(response);
    throw new SignatureApiError(`API je vrnil ${response.status}${detail ? `: ${detail}` : ""}`, response.status);
  }

  const body = (await response.json()) as Partial<RenderedSignature>;
  if (typeof body?.html !== "string" || typeof body.hash !== "string") {
    throw new SignatureApiError("API je vrnil nepričakovan odgovor (manjka html ali hash).");
  }

  return body as RenderedSignature;
}

/**
 * Podpis za prijavljenega uporabnika: z Entra žetonom, če je prijava nastavljena.
 * Če žetona ni mogoče dobiti, se v razvoju uporabi razvojna glava, sicer napaka
 * (klicatelj nato vstavi podpis iz predpomnilnika).
 */
export async function fetchSignatureForUser(
  fetchFn: FetchLike,
  config: AddinConfig,
  userEmail: string,
  kind: SignatureKind,
  getToken?: () => Promise<string>,
): Promise<RenderedSignature> {
  let token: string | undefined;
  if (getToken) {
    try {
      token = await getToken();
    } catch (error) {
      if (!config.devAuth) {
        throw error;
      }
    }
  }

  return fetchSignature(fetchFn, config, userEmail, kind, token);
}

// ---------- Predpomnilnik v Office roamingSettings ----------
// Zadnji podpis shranimo, da ga lahko vstavimo takoj, tudi ko API ni dosegljiv.

export interface CachedSignature {
  html: string;
  hash: string;
}

export type SignatureCache = Partial<Record<SignatureKind, CachedSignature>>;

export function parseCache(raw: unknown): SignatureCache {
  if (!raw || typeof raw !== "object") {
    return {};
  }

  const result: SignatureCache = {};
  for (const kind of ["new", "reply"] as const) {
    const entry = (raw as Record<string, unknown>)[kind] as Partial<CachedSignature> | undefined;
    if (entry && typeof entry.html === "string" && typeof entry.hash === "string") {
      result[kind] = { html: entry.html, hash: entry.hash };
    }
  }

  return result;
}

export function withCached(cache: SignatureCache, kind: SignatureKind, signature: RenderedSignature): SignatureCache {
  return { ...cache, [kind]: { html: signature.html, hash: signature.hash } };
}

/** roamingSettings ima omejitev 32 KB za vse skupaj — prevelikega podpisa ne shranimo. */
export const MAX_CACHE_BYTES = 30_000;

export function fitsInCache(cache: SignatureCache): boolean {
  return new TextEncoder().encode(JSON.stringify(cache)).length <= MAX_CACHE_BYTES;
}

export interface ResolvedSignature {
  html: string;
  hash: string;
  fromCache: boolean;
  error?: string;
  /** Samo pri svežem podpisu (predpomnilnik hrani le povezano različico). */
  embeddedHtml?: string;
  images?: SignatureImage[];
}

/**
 * Najprej poskusi API; če ne uspe, uporabi zadnji znani podpis iz predpomnilnika.
 * Napako vrže samo, če ni ne API-ja ne predpomnilnika.
 */
export async function resolveSignature(
  load: () => Promise<RenderedSignature>,
  cache: SignatureCache,
  kind: SignatureKind,
): Promise<{ signature: ResolvedSignature; cache: SignatureCache }> {
  try {
    const fresh = await load();
    return {
      signature: {
        html: fresh.html,
        hash: fresh.hash,
        fromCache: false,
        ...(fresh.embeddedHtml && fresh.images?.length ? { embeddedHtml: fresh.embeddedHtml, images: fresh.images } : {}),
      },
      cache: withCached(cache, kind, fresh),
    };
  } catch (error) {
    const cached = cache[kind];
    if (!cached) {
      throw error;
    }

    return {
      signature: { ...cached, fromCache: true, error: describe(error) },
      cache,
    };
  }
}

async function readProblemDetail(response: Response): Promise<string | undefined> {
  try {
    const text = await response.text();
    if (!text) return undefined;
    try {
      const problem = JSON.parse(text) as { detail?: string; title?: string };
      return problem.detail ?? problem.title ?? text.slice(0, 200);
    } catch {
      return text.slice(0, 200);
    }
  } catch {
    return undefined;
  }
}

export function describe(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

// ---------- Moji podatki (polja, ki jih uporabnik uredi sam) ----------

export interface MyField {
  key: string;
  label: string;
  value: string | null;
}

function identityHeaders(config: AddinConfig, userEmail: string, accessToken?: string): Record<string, string> {
  const headers: Record<string, string> = { Accept: "application/json", "X-SignetMail-Client": "addin" };
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  else if (config.devAuth) headers[DEV_USER_HEADER] = userEmail;
  return headers;
}

function apiUrl(apiBaseUrl: string, path: string): string {
  const base = apiBaseUrl.endsWith("/") ? apiBaseUrl : `${apiBaseUrl}/`;
  return new URL(path, base).toString();
}

export async function fetchMyFields(fetchFn: FetchLike, config: AddinConfig, userEmail: string, accessToken?: string): Promise<MyField[]> {
  const response = await fetchFn(apiUrl(config.apiBaseUrl, "api/v1/me/fields"), { method: "GET", headers: identityHeaders(config, userEmail, accessToken) });
  if (!response.ok) {
    const detail = await readProblemDetail(response);
    throw new SignatureApiError(`API je vrnil ${response.status}${detail ? `: ${detail}` : ""}`, response.status);
  }

  return (await response.json()) as MyField[];
}

export async function saveMyFields(
  fetchFn: FetchLike,
  config: AddinConfig,
  userEmail: string,
  values: Record<string, string>,
  accessToken?: string,
): Promise<void> {
  const headers = { ...identityHeaders(config, userEmail, accessToken), "Content-Type": "application/json" };
  const response = await fetchFn(apiUrl(config.apiBaseUrl, "api/v1/me/fields"), { method: "PUT", headers, body: JSON.stringify({ values }) });
  if (!response.ok) {
    const detail = await readProblemDetail(response);
    throw new SignatureApiError(`API je vrnil ${response.status}${detail ? `: ${detail}` : ""}`, response.status);
  }
}
