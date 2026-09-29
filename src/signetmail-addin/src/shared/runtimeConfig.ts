/**
 * Nastavitve add-ina ob zagonu (brez Office.js, zato testljivo).
 *
 * Add-in prebere config.json poleg svojih HTML datotek:
 *  - lokalni razvoj: datoteko zapiše scripts/build.mjs iz okoljskih spremenljivk,
 *  - gostovano na API-ju (/addin/): datoteko sestavi API iz svojih nastavitev (ista prijava kot portal).
 * Tako ena zgradba add-ina deluje na vsakem strežniku, brez ponovnega builda.
 */

import type { AddinConfig } from "./signature";

/** Prijava prek Entra ID z Nested App Auth (MSAL v gostitelju Outlook). */
export interface AddinAuthConfig {
  clientId: string;
  /** npr. https://login.microsoftonline.com/<tenant-id> */
  authority: string;
  /** npr. api://<client-id>/access_as_user */
  scope: string;
}

export interface AddinRuntimeConfig extends AddinConfig {
  auth?: AddinAuthConfig;
}

function nonEmpty(value: unknown): value is string {
  return typeof value === "string" && value.trim().length > 0;
}

/** Iz neznanega JSON-a vzame samo veljavna polja; kar manjka, vzame iz rezervnih (build) nastavitev. */
export function parseRuntimeConfig(raw: unknown, fallback: AddinConfig): AddinRuntimeConfig {
  const source = raw && typeof raw === "object" ? (raw as Record<string, unknown>) : {};
  const result: AddinRuntimeConfig = {
    apiBaseUrl: nonEmpty(source.apiBaseUrl) ? source.apiBaseUrl : fallback.apiBaseUrl,
    devAuth: typeof source.devAuth === "boolean" ? source.devAuth : fallback.devAuth,
  };

  const auth = source.auth && typeof source.auth === "object" ? (source.auth as Record<string, unknown>) : undefined;
  if (auth && nonEmpty(auth.clientId) && nonEmpty(auth.authority) && nonEmpty(auth.scope)) {
    result.auth = { clientId: auth.clientId, authority: auth.authority, scope: auth.scope };
  }

  return result;
}

/**
 * Prebere config.json; če ga ni ali ni berljiv, ostanejo nastavitve iz builda.
 * Brez prijave (auth) add-in deluje samo z razvojno prijavo ali iz predpomnilnika.
 */
export async function loadRuntimeConfig(
  fetchFn: (input: string, init?: RequestInit) => Promise<Response>,
  url: string,
  fallback: AddinConfig,
): Promise<AddinRuntimeConfig> {
  try {
    const response = await fetchFn(url, { headers: { Accept: "application/json" }, cache: "no-store" });
    if (!response.ok) {
      return { ...fallback };
    }

    return parseRuntimeConfig(await response.json(), fallback);
  } catch {
    return { ...fallback };
  }
}
