/**
 * Nested App Auth: MSAL teče v gostitelju (novi Outlook, Outlook na spletu, Mac) in uporabi račun,
 * s katerim je uporabnik že prijavljen v Outlook — brez ločene prijave in brez strežniške izmenjave žetonov.
 *
 * Registracija aplikacije v Entra potrebuje SPA redirect URI "brk-multihub://<domena add-ina>".
 * Klasični Outlook (JS-only runtime) NAA ne podpira; tam podpis vstavlja Windows agent.
 */

import { createNestablePublicClientApplication, type IPublicClientApplication } from "@azure/msal-browser";
import { acquireApiToken, AuthError } from "./auth";
import type { AddinAuthConfig } from "./runtimeConfig";

let client: Promise<IPublicClientApplication> | undefined;
let clientKey = "";

export function isNaaSupported(): boolean {
  try {
    return Office.context.requirements.isSetSupported("NestedAppAuth", "1.1");
  } catch {
    return false;
  }
}

function getClient(auth: AddinAuthConfig): Promise<IPublicClientApplication> {
  const key = `${auth.clientId}|${auth.authority}`;
  if (!client || key !== clientKey) {
    clientKey = key;
    client = createNestablePublicClientApplication({
      auth: { clientId: auth.clientId, authority: auth.authority },
      cache: { cacheLocation: "localStorage" },
    });
  }

  return client;
}

/** Žeton za API ali napaka, če prijava ni nastavljena ali je gostitelj ne podpira. */
export async function getApiToken(auth: AddinAuthConfig | undefined, interactive: boolean): Promise<string> {
  if (!auth) {
    throw new AuthError("Prijava ni nastavljena (config.json nima auth).");
  }

  if (!isNaaSupported()) {
    throw new AuthError("Ta Outlook ne podpira prijave v dodatkih (NestedAppAuth 1.1).");
  }

  return acquireApiToken(await getClient(auth), auth.scope, interactive);
}
