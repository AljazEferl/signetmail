import type { AuthClient } from "./auth";
import { readStoredLang, translate } from "../i18n";
import type {
  AccessEntry,
  AuditEntry,
  Campaign,
  CampaignInput,
  CampaignStats,
  ConnectionsInfo,
  CreatedToken,
  DirectoryGroups,
  DirectoryUser,
  GoogleStatus,
  ImportResult,
  LibraryImage,
  License,
  Me,
  Organization,
  Overview,
  PersonalFieldDefinition,
  PlatformTenant,
  PortalConfig,
  PortalNotification,
  PortalRole,
  Preview,
  Resolved,
  Rule,
  RuleInput,
  ScopeType,
  SignatureKind,
  SyncResult,
  Template,
  TemplateContent,
  TemplateSummary,
  TemplateVersion,
  UserFilter,
  UserRow,
} from "./types";

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

export type Fetch = (input: string, init?: RequestInit) => Promise<Response>;

/** Iz odgovora ProblemDetails naredi berljivo sporočilo. */
export async function errorMessage(response: Response): Promise<string> {
  const text = await response.text().catch(() => "");
  try {
    const problem = JSON.parse(text) as { detail?: string; title?: string };
    if (problem.detail || problem.title) return problem.detail ?? problem.title!;
  } catch {
    // ni JSON
  }

  const lang = readStoredLang();
  switch (response.status) {
    case 401:
      return translate(lang, "error.expired");
    case 403:
      return translate(lang, "error.forbidden");
    case 429:
      return translate(lang, "error.rateLimited");
    default:
      return text.slice(0, 300) || translate(lang, "error.status", { status: response.status });
  }
}

export async function loadConfig(fetchFn: Fetch = fetch): Promise<PortalConfig> {
  const response = await fetchFn("/portal/config.json");
  if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
  return (await response.json()) as PortalConfig;
}

export class PortalApi {
  constructor(
    private readonly auth: AuthClient,
    private readonly fetchFn: Fetch = (input, init) => fetch(input, init),
  ) {}

  private request<T>(method: string, path: string, body?: unknown): Promise<T> {
    return this.send<T>(method, `/api/portal${path}`, body);
  }

  private async send<T>(method: string, url: string, body?: unknown): Promise<T> {
    const headers: Record<string, string> = { Accept: "application/json", ...(await this.auth.headers()) };
    if (body !== undefined) headers["Content-Type"] = "application/json";

    const response = await this.fetchFn(url, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });

    if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
    if (response.status === 204) return undefined as T;
    const text = await response.text();
    return (text ? JSON.parse(text) : undefined) as T;
  }

  me = () => this.request<Me>("GET", "/me");

  platformTenants = () => this.send<PlatformTenant[]>("GET", "/api/platform/tenants");
  setTenantStatus = (id: string, status: "Active" | "Suspended") => this.send<void>("POST", `/api/platform/tenants/${id}/status`, { status });
  deleteTenant = (id: string, confirm: string) => this.send<void>("DELETE", `/api/platform/tenants/${id}?confirm=${encodeURIComponent(confirm)}`);
  extendTenantTrial = (id: string, days: number) => this.send<void>("POST", `/api/platform/tenants/${id}/trial`, { days });
  setTenantLicense = (id: string, key: string) => this.send<void>("PUT", `/api/platform/tenants/${id}/license`, { key });

  /** SaaS vpis: ali je organizacija prijavljenega uporabnika že vpisana (404 = enonajemniški način). */
  onboardingStatus = () => this.send<{ registered: boolean; name?: string | null; consented?: boolean; status?: string | null }>("GET", "/api/onboarding/status");
  registerOrganization = (companyName: string, acceptTerms: boolean) =>
    this.send<{ registered: boolean }>("POST", "/api/onboarding/register", { companyName, acceptTerms });
  consentUrl = () => this.send<{ url: string }>("GET", "/api/onboarding/consent-url");

  organizations = () => this.request<Organization[]>("GET", "/organizations");
  createOrganization = (input: { name: string; slug: string; parentId: string | null; fields?: Record<string, string> }) =>
    this.request<{ id: string }>("POST", "/organizations", input);
  updateOrganization = (id: string, input: { name: string; parentId: string | null; fields: Record<string, string> }) =>
    this.request<void>("PUT", `/organizations/${id}`, input);
  deleteOrganization = (id: string) => this.request<void>("DELETE", `/organizations/${id}`);

  /** Naloži logotip (PNG, JPEG ali GIF, do 1 MB); vrne javni naslov slike. Telo je sama slika, ne obrazec. */
  async uploadLogo(id: string, file: Blob): Promise<{ url: string }> {
    const headers: Record<string, string> = { Accept: "application/json", ...(await this.auth.headers()), "Content-Type": file.type };
    const response = await this.fetchFn(`/api/portal/organizations/${id}/logo`, { method: "POST", headers, body: file });
    if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
    return (await response.json()) as { url: string };
  }

  personalFields = () => this.request<PersonalFieldDefinition[]>("GET", "/personal-fields");
  savePersonalFields = (fields: PersonalFieldDefinition[]) => this.request<void>("PUT", "/personal-fields", fields);
  notifications = () => this.request<PortalNotification[]>("GET", "/notifications");
  images = () => this.request<LibraryImage[]>("GET", "/images");
  deleteImage = (id: string) => this.request<void>("DELETE", `/images/${id}`);

  /** Naloži sliko v knjižnico (PNG, JPEG ali GIF, do 1 MB). Telo je sama slika. */
  async uploadImage(file: File, kind: "image" | "banner" = "image"): Promise<LibraryImage> {
    const headers: Record<string, string> = { Accept: "application/json", ...(await this.auth.headers()), "Content-Type": file.type };
    const url = `/api/portal/images?kind=${kind}&name=${encodeURIComponent(file.name)}`;
    const response = await this.fetchFn(url, { method: "POST", headers, body: file });
    if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
    return (await response.json()) as LibraryImage;
  }

  templates = (organizationId: string) => this.request<TemplateSummary[]>("GET", `/organizations/${organizationId}/templates`);
  createTemplate = (organizationId: string, input: { slug: string; name: string; description?: string; copyFromTemplateId?: string | null }) =>
    this.request<{ id: string }>("POST", `/organizations/${organizationId}/templates`, input);
  template = (id: string) => this.request<Template>("GET", `/templates/${id}`);
  saveTemplate = (id: string, input: TemplateContent & { name: string; description: string | null }) =>
    this.request<TemplateSummary>("PUT", `/templates/${id}`, input);
  deleteTemplate = (id: string) => this.request<void>("DELETE", `/templates/${id}`);
  submitTemplate = (id: string) => this.request<TemplateSummary>("POST", `/templates/${id}/submit`);
  publishTemplate = (id: string, comment: string) => this.request<TemplateSummary>("POST", `/templates/${id}/publish`, { comment });
  disableTemplate = (id: string) => this.request<TemplateSummary>("POST", `/templates/${id}/disable`);
  enableTemplate = (id: string) => this.request<TemplateSummary>("POST", `/templates/${id}/enable`);
  versions = (id: string) => this.request<TemplateVersion[]>("GET", `/templates/${id}/versions`);
  restoreVersion = (id: string, version: number) => this.request<TemplateSummary>("POST", `/templates/${id}/versions/${version}/restore`);
  preview = (
    id: string,
    input: { upn?: string | null; kind?: SignatureKind; source?: "draft" | "live"; version?: number | null; organizationId?: string | null; content?: TemplateContent | null; hideOptional?: boolean },
  ) => this.request<Preview>("POST", `/templates/${id}/preview`, input);

  /** Pretvori obstoječ podpis v predlogo (nič se ne shrani). */
  importSignature = (input: { organizationId: string; html: string; sampleUpn: string | null }) =>
    this.request<ImportResult>("POST", "/import", input);

  campaigns = () => this.request<Campaign[]>("GET", "/campaigns");
  createCampaign = (organizationId: string, input: CampaignInput) =>
    this.request<{ id: string }>("POST", `/organizations/${organizationId}/campaigns`, input);
  updateCampaign = (id: string, input: CampaignInput) => this.request<void>("PUT", `/campaigns/${id}`, input);
  deleteCampaign = (id: string) => this.request<void>("DELETE", `/campaigns/${id}`);
  approveCampaign = (id: string) => this.request<void>("POST", `/campaigns/${id}/approve`);
  campaignStats = (id: string, days = 90) => this.request<CampaignStats>("GET", `/campaigns/${id}/stats?days=${days}`);
  /** CSV s statistiko (z glavo za prijavo, zato ne gre za navadno povezavo). */
  async campaignStatsCsv(id: string): Promise<Blob> {
    const response = await this.fetchFn(`/api/portal/campaigns/${id}/stats.csv`, { headers: await this.auth.headers() });
    if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
    return response.blob();
  }

  telemetryStatus = () => this.request<{ available: boolean; consent: string }>("GET", "/telemetry");
  setTelemetry = (granted: boolean) => this.request<void>("PUT", "/telemetry", { granted });
  telemetrySummary = () => this.request<{ installations: number; activeLast30Days: number; byBucket: Record<string, number> }>("GET", "/telemetry/summary");

  /** Izvoz vseh podatkov organizacije (JSON; samo Lastnik). */
  async exportData(): Promise<Blob> {
    const response = await this.fetchFn("/api/portal/export", { headers: await this.auth.headers() });
    if (!response.ok) throw new ApiError(await errorMessage(response), response.status);
    return response.blob();
  }

  rules = () => this.request<Rule[]>("GET", "/rules");
  createRule = (organizationId: string, input: RuleInput) => this.request<{ id: string }>("POST", `/organizations/${organizationId}/rules`, input);
  updateRule = (id: string, input: RuleInput) => this.request<void>("PUT", `/rules/${id}`, input);
  deleteRule = (id: string) => this.request<void>("DELETE", `/rules/${id}`);

  access = (scopeType?: ScopeType, scopeId?: string | null) => {
    const query = scopeType ? `?scopeType=${scopeType}${scopeId ? `&scopeId=${scopeId}` : ""}` : "";
    return this.request<AccessEntry[]>("GET", `/access${query}`);
  };
  grant = (input: { principal: string; role: PortalRole; scopeType: ScopeType; scopeId: string | null; displayName?: string | null }) =>
    this.request<AccessEntry>("POST", "/access", input);
  revoke = (id: string) => this.request<void>("DELETE", `/access/${id}`);

  directoryGroups = (q: string, take = 20) => this.request<DirectoryGroups>("GET", `/directory/groups?q=${encodeURIComponent(q)}&take=${take}`);
  directory = (q: string, take = 20) => this.request<DirectoryUser[]>("GET", `/directory/users?q=${encodeURIComponent(q)}&take=${take}`);
  overview = () => this.request<Overview>("GET", "/overview");
  syncDirectory = () => this.request<SyncResult>("POST", "/directory/sync");
  users = (search: string, filter: UserFilter) =>
    this.request<UserRow[]>("GET", `/users?search=${encodeURIComponent(search)}&filter=${filter}&take=500`);
  resolve = (upn: string) => this.request<Resolved>("GET", `/resolve?upn=${encodeURIComponent(upn)}`);
  license = () => this.request<License>("GET", "/license");
  applyLicense = (key: string) => this.request<License>("PUT", "/license", { key });
  google = () => this.request<GoogleStatus>("GET", "/google");
  googlePush = (force = false) => this.request<GoogleStatus>("POST", `/google/push${force ? "?force=true" : ""}`);
  connections = () => this.request<ConnectionsInfo>("GET", "/connections");
  createToken = (name: string, expiresInDays: number | null, canWrite: boolean) =>
    this.request<CreatedToken>("POST", "/connections/tokens", { name, expiresInDays, canWrite });
  revokeToken = (id: string) => this.request<void>("DELETE", `/connections/tokens/${id}`);
  audit = (organizationId?: string | null, take = 200) =>
    this.request<AuditEntry[]>("GET", `/audit?take=${take}${organizationId ? `&organizationId=${organizationId}` : ""}`);
}
