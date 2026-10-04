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
  /** Samo Google: izriše gumb "Prijava z Google" v dani element. */
  renderSignInButton?(element: HTMLElement, onSignedIn: () => void): Promise<void>;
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

interface GoogleIdentity {
  accounts: {
    id: {
      initialize(config: { client_id: string; callback: (response: { credential: string }) => void; auto_select?: boolean }): void;
      renderButton(element: HTMLElement, options: Record<string, unknown>): void;
      disableAutoSelect(): void;
    };
  };
}

const GOOGLE_STORAGE_KEY = "signetmail.googleCredential";
const GOOGLE_SCRIPT = "https://accounts.google.com/gsi/client";

function readCredential(): { token: string; email: string; name: string; exp: number } | null {
  const token = window.sessionStorage.getItem(GOOGLE_STORAGE_KEY);
  if (!token) return null;
  try {
    const payload = JSON.parse(atob(token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/"))) as {
      email?: string;
      name?: string;
      exp?: number;
    };
    if (!payload.email || !payload.exp || payload.exp * 1000 <= Date.now()) return null;
    return { token, email: payload.email, name: payload.name ?? payload.email, exp: payload.exp };
  } catch {
    return null;
  }
}

function loadGoogleScript(): Promise<GoogleIdentity> {
  const existing = (window as unknown as { google?: GoogleIdentity }).google;
  if (existing?.accounts) return Promise.resolve(existing);
  return new Promise((resolve, reject) => {
    const script = document.createElement("script");
    script.src = GOOGLE_SCRIPT;
    script.async = true;
    script.onload = () => resolve((window as unknown as { google: GoogleIdentity }).google);
    script.onerror = () => reject(new Error("Google Sign-In se ni naložil."));
    document.head.appendChild(script);
  });
}

/** Prijava z Google računom (Google Identity Services): ID token se pošilja kot Bearer in velja približno eno uro. */
class GoogleAuth implements AuthClient {
  readonly mode = "google" as const;

  constructor(private readonly clientId: string) {}

  get account() {
    const credential = readCredential();
    return credential ? { upn: credential.email, name: credential.name } : null;
  }

  async headers(): Promise<Record<string, string>> {
    const credential = readCredential();
    return credential ? { Authorization: `Bearer ${credential.token}` } : {};
  }

  async signIn(): Promise<void> {
    throw new Error("Uporabite gumb Prijava z Google.");
  }

  async renderSignInButton(element: HTMLElement, onSignedIn: () => void): Promise<void> {
    const google = await loadGoogleScript();
    google.accounts.id.initialize({
      client_id: this.clientId,
      callback: ({ credential }) => {
        window.sessionStorage.setItem(GOOGLE_STORAGE_KEY, credential);
        onSignedIn();
      },
    });
    google.accounts.id.renderButton(element, { theme: "outline", size: "large", text: "signin_with", width: 280 });
  }

  async signOut(): Promise<void> {
    window.sessionStorage.removeItem(GOOGLE_STORAGE_KEY);
    (window as unknown as { google?: GoogleIdentity }).google?.accounts.id.disableAutoSelect();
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
    case "google":
      if (!config.googleClientId) throw new Error("Portal nima nastavljenega SignetMail:Google:ClientId.");
      return new GoogleAuth(config.googleClientId);
    case "dev":
      return new DevAuth(config.devUserHeader ?? "X-SignetMail-Dev-User");
    default:
      return new NoAuth();
  }
}
