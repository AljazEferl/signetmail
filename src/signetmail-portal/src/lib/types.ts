// Tipi odgovorov /api/portal (zrcalo PortalDtos.cs).

export type PortalRole = "None" | "Viewer" | "Editor" | "Admin" | "Owner";
export type ScopeType = "Global" | "Organization" | "Template";
export type TemplateStatus = "Draft" | "Live" | "Disabled";
export type SignatureKind = "New" | "Reply";

export interface Me {
  upn: string;
  displayName: string;
  globalRole: PortalRole;
  isOwner: boolean;
  hasAnyAccess: boolean;
  /** Žeton vsebuje preveč skupin, zato se vloge, dodeljene skupinam, ne ujemajo. */
  groupsOverage?: boolean;
  /** SaaS: organizacija še ni dala administratorskega soglasja za branje imenika. */
  consentRequired?: boolean;
  /** Skrbnik storitve (SaaS): vidi konzolo ponudnika. */
  isPlatformAdmin?: boolean;
}

export interface Organization {
  id: string;
  slug: string;
  name: string;
  parentId: string | null;
  fields: Record<string, string>;
  effectiveFields: Record<string, string>;
  role: PortalRole;
  templateCount: number;
  updatedUtc: string;
}

export interface TemplateSummary {
  id: string;
  organizationId: string;
  slug: string;
  name: string;
  description: string | null;
  status: TemplateStatus;
  publishedVersion: number | null;
  hasUnpublishedChanges: boolean;
  reviewRequested: boolean;
  reviewRequestedBy: string | null;
  updatedUtc: string;
  updatedBy: string;
  role: PortalRole;
}

export interface TemplateContent {
  newHtml: string;
  newText: string;
  replyHtml: string | null;
  replyText: string | null;
}

export interface Template extends TemplateContent {
  summary: TemplateSummary;
}

export interface TemplateVersion {
  version: number;
  comment: string | null;
  publishedUtc: string;
  publishedBy: string;
  isLive: boolean;
}

export interface Preview {
  html: string;
  text: string;
  hash: string;
  userUpn: string;
  userDisplayName: string;
  organizationName: string;
}

export interface Rule {
  id: string;
  organizationId: string;
  organizationName: string;
  templateId: string;
  templateName: string;
  priority: number;
  enabled: boolean;
  description: string | null;
  department: string | null;
  companyName: string | null;
  upnSuffix: string | null;
  people: string[];
  groups: AudienceGroup[];
  canEdit: boolean;
  /** Akcija: pravilo velja od/do (ISO, UTC); prazno = brez omejitve. */
  startsUtc: string | null;
  endsUtc: string | null;
  /** Stanje glede na čas na strežniku. */
  state: RuleState;
}

export type RuleState = "Active" | "Scheduled" | "Expired" | "Disabled";

export interface RuleInput {
  templateId: string;
  priority?: number | null;
  enabled: boolean;
  description?: string | null;
  department?: string | null;
  companyName?: string | null;
  upnSuffix?: string | null;
  people?: string[];
  groups?: AudienceGroup[];
  startsUtc?: string | null;
  endsUtc?: string | null;
}

export interface ImportResult {
  /** Predloga (Liquid) in njena besedilna verzija. */
  html: string;
  text: string;
  /** Predogled za vzorčno osebo. */
  previewHtml: string;
  previewText: string;
  sampleUpn: string;
  sampleDisplayName: string;
  replacements: { variable: string; source: string; count: number }[];
  notes: { code: string; detail: string | null }[];
}

export interface AccessEntry {
  id: string;
  principal: string;
  displayName: string | null;
  role: PortalRole;
  scopeType: ScopeType;
  scopeId: string | null;
  createdUtc: string;
  createdBy: string;
}

export interface AudienceGroup {
  id: string;
  name: string;
}

export interface DirectoryGroups {
  groups: AudienceGroup[];
  /** Napaka branja skupin iz imenika (npr. manjka pravica); null = v redu. */
  error: string | null;
}

/** Občinstvo pravila ali kampanje: imenovane osebe in skupine ALI atributi (ali oboje, kar velja kot IN). */
export interface AudienceInput {
  department?: string | null;
  companyName?: string | null;
  upnSuffix?: string | null;
  people?: string[];
  groups?: AudienceGroup[];
}

export interface DirectoryUser {
  upn: string;
  displayName: string;
  jobTitle: string | null;
  department: string | null;
  companyName: string | null;
}

export interface Resolved {
  upn: string;
  displayName: string;
  templateSlug: string | null;
  templateName: string | null;
  organizationSlug: string | null;
  organizationName: string | null;
  html: string | null;
  message: string | null;
  ruleName?: string | null;
  rulePriority?: number | null;
  campaignName?: string | null;
  /** Podpis za odgovor/posredovanje, če se razlikuje od podpisa za nov e-mail. */
  replyHtml?: string | null;
}

export interface AuditEntry {
  id: string;
  timestampUtc: string;
  actor: string;
  action: string;
  entityType: string;
  entityId: string | null;
  organizationId: string | null;
  summary: string;
}

export interface PortalConfig {
  authMode: "entra" | "google" | "dev" | "none";
  clientId: string | null;
  googleClientId: string | null;
  authority: string | null;
  apiScope: string | null;
  devUserHeader: string | null;
}

export type CampaignState = "Pending" | "Active" | "Scheduled" | "Ended" | "Disabled";

export interface Campaign {
  id: string;
  organizationId: string;
  organizationName: string;
  name: string;
  bannerUrl: string;
  targetUrl: string;
  altText: string;
  utmCampaign: string;
  includeInReplies: boolean;
  priority: number;
  enabled: boolean;
  department: string | null;
  companyName: string | null;
  upnSuffix: string | null;
  people: string[];
  groups: AudienceGroup[];
  startsUtc: string | null;
  endsUtc: string | null;
  state: CampaignState;
  canEdit: boolean;
  canDelete: boolean;
  /** Admin sme kampanjo potrditi. */
  canApprove: boolean;
  approvedBy: string | null;
  /** Vstavitve v nova sporočila (pošiljateljeva stran). */
  served: number;
  /** Kliki ljudi na pasico. */
  clicks: number;
}

export interface CampaignInput {
  name: string;
  bannerUrl: string;
  targetUrl: string;
  altText: string;
  utmCampaign?: string | null;
  includeInReplies: boolean;
  priority?: number | null;
  enabled: boolean;
  department?: string | null;
  companyName?: string | null;
  upnSuffix?: string | null;
  people?: string[];
  groups?: AudienceGroup[];
  startsUtc?: string | null;
  endsUtc?: string | null;
}

export interface CampaignStats {
  id: string;
  name: string;
  served: number;
  clicks: number;
  days: { day: string; served: number; clicks: number }[];
}

export interface License {
  state: "Active" | "Grace" | "Expired";
  kind: "Trial" | "Paid" | "Internal" | "Community";
  builtInTrial: boolean;
  customer: string;
  expiresUtc: string | null;
  daysLeft: number | null;
  maxUsers: number;
  activeUsers: number;
  overLimit: boolean;
  writesAllowed: boolean;
  verificationAvailable: boolean;
  graceDays: number;
  /** Funkcije Pro (kampanje, povezave z UI, Pregled, Uporabniki); v Community nad mejo brez licence false. */
  proFeatures: boolean;
  freeUsers: number;
}

export interface GoogleStatus {
  configured: boolean;
  pushEnabled: boolean;
  adminEmail: string | null;
  lastRunUtc: string | null;
  pushed: number;
  unchanged: number;
  skipped: number;
  failed: number;
  errors: string[];
}

export interface ApiTokenInfo {
  id: string;
  name: string;
  prefix: string;
  createdBy: string;
  createdUtc: string;
  expiresUtc: string | null;
  lastUsedUtc: string | null;
  revokedUtc: string | null;
  canWrite: boolean;
}

export interface ConnectionsInfo {
  enabled: boolean;
  endpoint: string;
  tokens: ApiTokenInfo[];
}

export interface CreatedToken {
  token: ApiTokenInfo;
  secret: string;
  endpoint: string;
  urlWithToken: string;
}

export interface PlatformTenant {
  id: string;
  name: string;
  entraTenantId: string;
  primaryDomain: string | null;
  status: "Active" | "Suspended" | "Pending";
  createdUtc: string;
  consentedUtc: string | null;
  license: License;
  directoryUsers: number;
  lastSyncUtc: string | null;
  lastError: string | null;
  isDefault: boolean;
}

/** Pregled: števila za nadzorno ploščo. */
export interface SyncResult {
  lastSyncUtc: string | null;
  directoryUsers: number;
  error: string | null;
}

export interface Overview {
  directoryUsers: number;
  usersWithSignature: number;
  publishedSignatures: number;
  rules: number;
  activeCampaigns: number;
  activeAddin: number;
  activeAgent: number;
  activeAny: number;
  lastSyncUtc: string | null;
  syncError: string | null;
}

/** Oseba na strani Uporabniki: podpis in zadnja aktivnost po kanalu. */
export interface UserRow {
  upn: string;
  displayName: string;
  jobTitle: string | null;
  department: string | null;
  signature: string | null;
  lastAddinUtc: string | null;
  addinVersion: string | null;
  lastAgentUtc: string | null;
  agentVersion: string | null;
}

export type UserFilter = "" | "nosignature" | "inactive";

/** Slika v knjižnici. */
export interface LibraryImage {
  id: string;
  url: string;
  fileName: string;
  originalName: string | null;
  kind: "image" | "banner" | "logo";
  size: number;
  uploadedUtc: string;
  uploadedBy: string;
}

/** Obvestilo v portalu. */
export interface PortalNotification {
  kind: "review" | "campaign" | "sync" | "license";
  subject: string;
  actor: string | null;
  whenUtc: string | null;
  link: string;
}

/** Polje, ki ga uporabnik izpolni sam (user.my.<key>). */
export interface PersonalFieldDefinition {
  key: string;
  label: string;
}
