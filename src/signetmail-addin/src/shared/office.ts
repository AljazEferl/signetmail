/**
 * Tanke obloge okoli Office.js (callback → Promise) in skupni tok vstavljanja podpisa,
 * ki ga uporabljata podokno in samodejni zagon ob novem mailu.
 */

import type { AddinRuntimeConfig } from "./runtimeConfig";
import {
  CACHE_KEY,
  fetchSignatureForUser,
  fitsInCache,
  kindFromComposeType,
  parseCache,
  resolveSignature,
  SIGNATURE_HEADER,
  signatureHeaderValue,
  type ResolvedSignature,
  type SignatureKind,
} from "./signature";

function asPromise<T>(invoke: (callback: (result: Office.AsyncResult<T>) => void) => void): Promise<T> {
  return new Promise((resolve, reject) => {
    invoke((result) => {
      if (result.status === Office.AsyncResultStatus.Succeeded) {
        resolve(result.value);
      } else {
        reject(new Error(result.error?.message ?? "Office.js klic ni uspel"));
      }
    });
  });
}

function composeItem(): Office.MessageCompose {
  const item = Office.context.mailbox?.item as Office.MessageCompose | undefined;
  if (!item?.body) {
    throw new Error("Podpis lahko vstavim samo med pisanjem sporočila.");
  }

  return item;
}

export async function getComposeKind(): Promise<SignatureKind> {
  const item = composeItem();
  const info = await asPromise<{ composeType: string }>((cb) => item.getComposeTypeAsync(cb as never));
  return kindFromComposeType(info.composeType);
}

export function getUserEmail(): string {
  return Office.context.mailbox?.userProfile?.emailAddress ?? "";
}

function loadCache() {
  try {
    return parseCache(Office.context.roamingSettings?.get(CACHE_KEY));
  } catch {
    return {};
  }
}

async function saveCache(cache: ReturnType<typeof loadCache>): Promise<void> {
  const settings = Office.context.roamingSettings;
  if (!settings || !fitsInCache(cache)) {
    return;
  }

  settings.set(CACHE_KEY, cache);
  await asPromise<void>((cb) => settings.saveAsync(cb));
}

export interface InsertResult extends ResolvedSignature {
  kind: SignatureKind;
}

/** Od kod add-in dobi nastavitve in žeton — HTML runtime (NAA) in klasični Outlook se razlikujeta. */
export interface SignatureContext {
  config: AddinRuntimeConfig;
  /** Žeton za API; brez tega se uporabi razvojna prijava (če je vklopljena). */
  getToken?: () => Promise<string>;
}

/** Podpis za trenutnega uporabnika iz API-ja (brez predpomnilnika). */
export function loadSignature(context: SignatureContext, kind: SignatureKind) {
  return fetchSignatureForUser((input, init) => fetch(input, init), context.config, getUserEmail(), kind, context.getToken);
}

/**
 * Pridobi podpis (API → predpomnilnik) in ga vstavi v trenutno sporočilo.
 * @param kind če ni podan, se določi iz vrste sporočila (nov mail / odgovor).
 */
/**
 * Vdelane slike (logotip) priloži kot inline priloge in vrne HTML s cid: — prejemnik jih vidi brez klika
 * "prenesi slike". Če odjemalec tega ne podpira ali gre kaj narobe, ostane povezana različica.
 */
async function withInlineImages(item: Office.MessageCompose, signature: ResolvedSignature): Promise<string> {
  if (!signature.embeddedHtml || !signature.images?.length) return signature.html;
  if (!Office.context.requirements?.isSetSupported("Mailbox", "1.8")) return signature.html;
  // Na telefonu (iOS/Android) vdelanih prilog ne podpiramo zanesljivo: podpis ostane s povezanimi slikami.
  const platform = Office.context.platform;
  if (platform === Office.PlatformType.iOS || platform === Office.PlatformType.Android) return signature.html;
  try {
    const existing = await asPromise<Office.AttachmentDetailsCompose[]>((cb) => item.getAttachmentsAsync(cb));
    const names = new Set(existing.map((a) => a.name));
    for (const image of signature.images) {
      if (names.has(image.contentId)) continue; // ponovno vstavljanje ne podvoji prilog
      await asPromise<string>((cb) => item.addFileAttachmentFromBase64Async(image.base64, image.contentId, { isInline: true }, cb));
    }

    return signature.embeddedHtml;
  } catch {
    return signature.html;
  }
}

export async function insertSignature(context: SignatureContext, kind?: SignatureKind): Promise<InsertResult> {
  const item = composeItem();
  const resolvedKind = kind ?? (await getComposeKind());

  const { signature, cache } = await resolveSignature(
    () => loadSignature(context, resolvedKind),
    loadCache(),
    resolvedKind,
  );

  const html = await withInlineImages(item, signature);
  await asPromise<void>((cb) => item.body.setSignatureAsync(html, { coercionType: Office.CoercionType.Html }, cb));

  // Izklopi uporabnikov ročni podpis v Outlooku, sicer bi imel sporočilo dva.
  try {
    await asPromise<void>((cb) => item.disableClientSignatureAsync(cb));
  } catch {
    // Ni kritično (npr. starejši odjemalec).
  }

  // Označi sporočilo, da ima podpis SignetMail (glej SIGNATURE_HEADER). Mailbox 1.8+.
  try {
    await asPromise<void>((cb) =>
      item.internetHeaders.setAsync({ [SIGNATURE_HEADER]: signatureHeaderValue(resolvedKind, signature.hash) }, cb),
    );
  } catch {
    // Brez glave bi transportno pravilo podpis dodalo še enkrat — vseeno ne prekinjamo pisanja.
  }

  if (!signature.fromCache) {
    try {
      await saveCache(cache);
    } catch {
      // Predpomnilnik je samo pomoč; podpis je že vstavljen.
    }
  }

  return { ...signature, kind: resolvedKind };
}
