/**
 * Pridobivanje žetona za SignetMail API (brez Office.js in MSAL, zato testljivo).
 * Pravi odjemalec je MSAL "nestable" aplikacija (glej naa.ts); tu je samo vrstni red poskusov.
 */

export interface TokenRequest {
  scopes: string[];
}

/** Podmnožica MSAL IPublicClientApplication, ki jo potrebujemo. */
export interface TokenClient {
  acquireTokenSilent(request: TokenRequest): Promise<{ accessToken: string }>;
  acquireTokenPopup(request: TokenRequest): Promise<{ accessToken: string }>;
}

export class AuthError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "AuthError";
  }
}

/**
 * Najprej tiho (račun, s katerim je uporabnik prijavljen v Outlook). Okno za prijavo samo, če je
 * dovoljeno — v samodejnem zagonu ob novem mailu ni, v podoknu pa je.
 */
export async function acquireApiToken(client: TokenClient, scope: string, interactive: boolean): Promise<string> {
  const request: TokenRequest = { scopes: [scope] };
  try {
    return (await client.acquireTokenSilent(request)).accessToken;
  } catch (silentError) {
    if (!interactive) {
      throw new AuthError(`Tiha prijava ni uspela: ${message(silentError)}`);
    }

    try {
      return (await client.acquireTokenPopup(request)).accessToken;
    } catch (popupError) {
      throw new AuthError(`Prijava ni uspela: ${message(popupError)}`);
    }
  }
}

function message(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
