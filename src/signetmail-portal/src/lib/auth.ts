import {
  InteractionRequiredAuthError,
  PublicClientApplication,
  type AccountInfo,
} from "@azure/msal-browser";
import type { PortalConfig } from "./types";

/** Kako portal pridobi identiteto za klice API-ja. */
export interface AuthClient {
  readonly mode: PortalConfig["authMode"];
  /** null = ni prijave, pokaži prijavno stran. */
  readonly account: { upn: string; name: string } | null;
  headers(): Promise<Record<string, string>>;
  signIn(upn?: string): Promise<void>;
  signOut(): Promise<void>;
}

const DEV_STORAGE_KEY = "signetmail.devUser";

function readStorage(key: string): string | null {
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

function writeStorage(key: string, value: string | null): void {
  try {
    if (value === null) window.localStorage.removeItem(key);
    else window.localStorage.setItem(key, value);
  } catch {
    // Zasebni način brskalnika — prijava velja samo do osvežitve.
  }
}

/** SAMO razvoj: identiteta v glavi X-SignetMail-Dev-User (API jo sprejme le v okolju Development). */
class DevAuth implements AuthClient {
  readonly mode = "dev" as const;
  private upn: string | null;

  constructor(private readonly header: string) {
    this.upn = readStorage(DEV_STORAGE_KEY);
  }

  get account() {
    return this.upn ? { upn: this.upn, name: this.upn } : null;
  }

  async headers(): Promise<Record<string, string>> {
    return this.upn ? { [this.header]: this.upn } : {};
  }

  async signIn(upn?: string): Promise<void> {
    const value = upn?.trim().toLowerCase();
    if (!value) throw new Error("Vpišite UPN.");
    this.upn = value;
    writeStorage(DEV_STORAGE_KEY, value);
  }

  async signOut(): Promise<void> {
    this.upn = null;
    writeStorage(DEV_STORAGE_KEY, null);
  }
}

/** Prijava z Entra ID (MSAL, preusmeritev) in žeton za scope API-ja. */
class EntraAuth implements AuthClient {
  readonly mode = "entra" as const;
  private current: AccountInfo | null = null;

  private constructor(
    private readonly msal: PublicClientApplication,
    private readonly scope: string,
  ) {}

  static async create(config: PortalConfig): Promise<EntraAuth> {
    if (!config.clientId || !config.authority || !config.apiScope) {
      throw new Error("Portal nima nastavljene prijave Entra ID (SignetMail:Portal:ClientId, TenantId, ApiScope).");
    }

    const msal = new PublicClientApplication({
      auth: {
        clientId: config.clientId,
        authority: config.authority,
        redirectUri: `${window.location.origin}/portal/`,
      },
      cache: { cacheLocation: "sessionStorage" },
    });
    await msal.initialize();

    const client = new EntraAuth(msal, config.apiScope);
    const result = await msal.handleRedirectPromise();
    client.current = result?.account ?? msal.getActiveAccount() ?? msal.getAllAccounts()[0] ?? null;
    if (client.current) msal.setActiveAccount(client.current);
    return client;
  }

  get account() {
    return this.current ? { upn: this.current.username, name: this.current.name ?? this.current.username } : null;
  }

  async headers(): Promise<Record<string, string>> {
    if (!this.current) return {};
    try {
      const token = await this.msal.acquireTokenSilent({ scopes: [this.scope], account: this.current });
      return { Authorization: `Bearer ${token.accessToken}` };
    } catch (error) {
      if (error instanceof InteractionRequiredAuthError) {
        await this.msal.acquireTokenRedirect({ scopes: [this.scope], account: this.current });
      }

      throw error;
    }
  }

  async signIn(): Promise<void> {
    await this.msal.loginRedirect({ scopes: [this.scope], prompt: "select_account" });
  }

  async signOut(): Promise<void> {
    await this.msal.logoutRedirect({ account: this.current ?? undefined, postLogoutRedirectUri: `${window.location.origin}/portal/` });
  }
}

class NoAuth implements AuthClient {
  readonly mode = "none" as const;
  readonly account = null;
  async headers() {
    return {};
  }
  async signIn() {
    throw new Error("Prijava ni nastavljena. Nastavite SignetMail:Portal:ClientId ali zaženite API v okolju Development.");
  }
  async signOut() {}
}

export async function createAuthClient(config: PortalConfig): Promise<AuthClient> {
  switch (config.authMode) {
    case "entra":
      return EntraAuth.create(config);
    case "dev":
      return new DevAuth(config.devUserHeader ?? "X-SignetMail-Dev-User");
    default:
      return new NoAuth();
  }
}
