import {
  Body1,
  Button,
  Caption1,
  Checkbox,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Input,
  MessageBar,
  MessageBarBody,
  Spinner,
  Title2,
} from "@fluentui/react-components";
import {
  ArrowExitRegular,
  ChatMultipleRegular,
  BuildingMultipleRegular,
  CloudSyncRegular,
  DocumentSignatureRegular,
  FlowRegular,
  MegaphoneRegular,
  HistoryRegular,
  KeyRegular,
  PlugConnectedRegular,
  PersonKeyRegular,
  PersonSearchRegular,
  PeopleTeamRegular,
  DataPieRegular,
  PeopleRegular,
  ImageMultipleRegular,
  AlertRegular,
} from "@fluentui/react-icons";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from "react-router-dom";
import { LanguageSwitcher } from "./components/LanguageSwitcher";
import { useI18n } from "./i18n";
import { ApiError, PortalApi } from "./lib/api";
import type { AuthClient } from "./lib/auth";
import { PortalProvider, errorText, usePortal } from "./lib/context";
import { atLeast, roleLabelKeys } from "./lib/roles";
import type { License, Me } from "./lib/types";
import { AccessPage } from "./pages/AccessPage";
import { AuditPage } from "./pages/AuditPage";
import { ConnectionsPage } from "./pages/ConnectionsPage";
import { CheckPage } from "./pages/CheckPage";
import { OverviewPage } from "./pages/OverviewPage";
import { UsersPage } from "./pages/UsersPage";
import { ImagesPage } from "./pages/ImagesPage";
import { ProGate } from "./components/ProGate";
import { NotificationsPage } from "./pages/NotificationsPage";
import { EditorPage } from "./pages/EditorPage";
import { OrganizationsPage } from "./pages/OrganizationsPage";
import { CampaignsPage } from "./pages/CampaignsPage";
import { GooglePage } from "./pages/GooglePage";
import { LicensePage } from "./pages/LicensePage";
import { PlatformPage } from "./pages/PlatformPage";
import { RulesPage } from "./pages/RulesPage";
import { SignaturesPage } from "./pages/SignaturesPage";

export function App({ auth }: { auth: AuthClient }) {
  const [me, setMe] = useState<Me | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [signedIn, setSignedIn] = useState(auth.account !== null);
  const [needsOnboarding, setNeedsOnboarding] = useState(false);
  const [pending, setPending] = useState(false);
  const { t } = useI18n();

  useEffect(() => {
    if (!signedIn) return;
    const api = new PortalApi(auth);
    api
      .me()
      .then(setMe)
      .catch((e: unknown) => {
        // SaaS: organizacija prijavljenega uporabnika še ni vpisana → vpisni zaslon namesto napake.
        if (e instanceof ApiError && e.status === 403) {
          api
            .onboardingStatus()
            .then((status) => {
              if (!status.registered) setNeedsOnboarding(true);
              else if (status.status === "Pending") setPending(true);
              else setError(errorText(e));
            })
            .catch(() => setError(errorText(e)));
          return;
        }

        setError(errorText(e));
      });
  }, [auth, signedIn]);

  if (!signedIn) {
    return <LoginPage auth={auth} onSignedIn={() => setSignedIn(true)} />;
  }

  if (pending) {
    return (
      <Centered>
        <Title2>{t("onboarding.pending.title")}</Title2>
        <Body1>{t("onboarding.pending.body")}</Body1>
        <Button icon={<ArrowExitRegular />} appearance="subtle" onClick={() => void auth.signOut().then(() => window.location.reload())}>
          {t("app.signOut")}
        </Button>
        <LanguageSwitcher />
      </Centered>
    );
  }

  if (needsOnboarding) {
    return <OnboardingPage auth={auth} />;
  }

  if (error) {
    return (
      <Centered>
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
        <Button onClick={() => void auth.signOut().then(() => window.location.reload())}>{t("app.signOut")}</Button>
      </Centered>
    );
  }

  if (!me) {
    return (
      <Centered>
        <Spinner label={t("app.loading")} />
      </Centered>
    );
  }

  if (!me.hasAnyAccess) {
    return (
      <Centered>
        <Title2>{t("app.noAccess.title")}</Title2>
        <Body1>{t("app.noAccess.body", { upn: me.upn })}</Body1>
        <Button icon={<ArrowExitRegular />} onClick={() => void auth.signOut().then(() => window.location.reload())}>
          {t("app.signOut")}
        </Button>
        <LanguageSwitcher />
      </Centered>
    );
  }

  return (
    <PortalProvider auth={auth} me={me}>
      <BrowserRouter basename="/portal">
        <Shell>
          <Routes>
            <Route path="/" element={<SignaturesPage />} />
            <Route path="/organizations/:organizationId" element={<SignaturesPage />} />
            <Route path="/templates/:templateId" element={<EditorPage />} />
            <Route path="/rules" element={<RulesPage />} />
            <Route path="/campaigns" element={<CampaignsPage />} />
            <Route path="/check" element={<CheckPage />} />
            <Route path="/overview" element={<ProGate title={t("overview.title")}><OverviewPage /></ProGate>} />
            <Route path="/users" element={<ProGate title={t("users.title")}><UsersPage /></ProGate>} />
            <Route path="/images" element={<ImagesPage />} />
            <Route path="/notifications" element={<NotificationsPage />} />
            <Route path="/structure" element={<OrganizationsPage />} />
            <Route path="/access" element={<AccessPage />} />
            <Route path="/audit" element={<AuditPage />} />
            <Route path="/license" element={<LicensePage />} />
            <Route path="/google" element={<GooglePage />} />
            <Route path="/connections" element={<ConnectionsPage />} />
            <Route path="/platform" element={<PlatformPage />} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </Shell>
      </BrowserRouter>
    </PortalProvider>
  );
}

function OnboardingPage({ auth }: { auth: AuthClient }) {
  const { t } = useI18n();
  const [company, setCompany] = useState("");
  const [accepted, setAccepted] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const register = () => {
    setBusy(true);
    setError(null);
    new PortalApi(auth)
      .registerOrganization(company.trim(), accepted)
      .then(() => window.location.assign("/portal/"))
      .catch((e: unknown) => {
        setError(errorText(e));
        setBusy(false);
      });
  };

  return (
    <Centered>
      <Title2>{t("onboarding.title")}</Title2>
      <Body1>{t("onboarding.body")}</Body1>
      <Field label={t("onboarding.company")}>
        <Input value={company} onChange={(_, d) => setCompany(d.value)} />
      </Field>
      <Checkbox
        checked={accepted}
        onChange={(_, d) => setAccepted(d.checked === true)}
        label={
          <span>
            {t("onboarding.accept")}{" "}
            <a href="/legal/terms" target="_blank" rel="noreferrer">
              {t("onboarding.terms")}
            </a>
            ,{" "}
            <a href="/legal/dpa" target="_blank" rel="noreferrer">
              {t("onboarding.dpa")}
            </a>{" "}
            {t("onboarding.and")}{" "}
            <a href="/legal/privacy" target="_blank" rel="noreferrer">
              {t("onboarding.privacy")}
            </a>
          </span>
        }
      />
      {error && (
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
      )}
      <Button appearance="primary" disabled={busy || !accepted || company.trim().length < 2} onClick={register}>
        {busy ? t("onboarding.registering") : t("onboarding.register")}
      </Button>
      <Button icon={<ArrowExitRegular />} appearance="subtle" onClick={() => void auth.signOut().then(() => window.location.reload())}>
        {t("app.signOut")}
      </Button>
      <LanguageSwitcher />
    </Centered>
  );
}

/** SaaS: dokler skrbnik stranke ni odobril branja imenika, je v portalu opozorilo (samo Lastnik lahko odobri). */
function ConsentBanner() {
  const { api, me } = usePortal();
  const { t } = useI18n();
  const result = new URLSearchParams(window.location.search).get("consent");
  const [error, setError] = useState<string | null>(null);

  const grant = () =>
    api
      .consentUrl()
      .then((r) => window.location.assign(r.url))
      .catch((e: unknown) => setError(errorText(e)));

  return (
    <>
      {result === "ok" && (
        <MessageBar intent="success" style={{ marginBottom: 12 }}>
          <MessageBarBody>{t("onboarding.consent.ok")}</MessageBarBody>
        </MessageBar>
      )}
      {(result === "denied" || result === "invalid") && (
        <MessageBar intent="warning" style={{ marginBottom: 12 }}>
          <MessageBarBody>{t(result === "denied" ? "onboarding.consent.denied" : "onboarding.consent.invalid")}</MessageBarBody>
        </MessageBar>
      )}
      {me.consentRequired && (
        <MessageBar intent="warning" style={{ marginBottom: 12 }}>
          <MessageBarBody>
            <b>{t("onboarding.consent.title")}</b> {t("onboarding.consent.body")} {error}
            {me.isOwner && (
              <Button appearance="primary" size="small" style={{ marginLeft: 12 }} onClick={() => void grant()}>
                {t("onboarding.consent.button")}
              </Button>
            )}
          </MessageBarBody>
        </MessageBar>
      )}
    </>
  );
}

function Centered({ children }: { children: ReactNode }) {
  return <div className="login">{children}</div>;
}

function Shell({ children }: { children: ReactNode }) {
  const { me, auth, api, organizations } = usePortal();
  const { t } = useI18n();
  const { pathname } = useLocation();
  const [googleConfigured, setGoogleConfigured] = useState(false);
  const [pending, setPending] = useState(0);
  // Število obvestil v navigaciji se osveži ob vsaki menjavi strani.
  useEffect(() => {
    api
      .notifications()
      .then((items) => setPending(items.length))
      .catch(() => setPending(0));
  }, [api, pathname]);
  useEffect(() => {
    api
      .google()
      .then((g) => setGoogleConfigured(g.configured))
      .catch(() => setGoogleConfigured(false));
  }, [api]);
  const links = [
    { to: "/", label: t("nav.signatures"), icon: <DocumentSignatureRegular /> },
    { to: "/rules", label: t("nav.rules"), icon: <FlowRegular /> },
    { to: "/campaigns", label: t("nav.campaigns"), icon: <MegaphoneRegular /> },
    { to: "/images", label: t("nav.images"), icon: <ImageMultipleRegular /> },
  ];
  const adminLinks = [
    { to: "/notifications", label: t("nav.notifications"), icon: <AlertRegular />, badge: pending },
    { to: "/overview", label: t("nav.overview"), icon: <DataPieRegular /> },
    ...(me.isOwner || organizations.some((o) => atLeast(o.role, "Admin")) ? [{ to: "/users", label: t("nav.users"), icon: <PeopleRegular /> }] : []),
    { to: "/check", label: t("nav.check"), icon: <PersonSearchRegular /> },
    { to: "/structure", label: t("nav.organizations"), icon: <BuildingMultipleRegular /> },
    { to: "/access", label: t("nav.access"), icon: <PersonKeyRegular /> },
    { to: "/audit", label: t("nav.audit"), icon: <HistoryRegular /> },
    ...(googleConfigured ? [{ to: "/google", label: t("nav.google"), icon: <CloudSyncRegular /> }] : []),
    ...(me.isOwner ? [{ to: "/connections", label: t("nav.connections"), icon: <PlugConnectedRegular /> }] : []),
    { to: "/license", label: t("nav.license"), icon: <KeyRegular /> },
    ...(me.isPlatformAdmin ? [{ to: "/platform", label: t("nav.platform"), icon: <PeopleTeamRegular /> }] : []),
  ];
  // "Podpisi" ostane izbrana tudi pri izbrani organizaciji in v urejevalniku podpisa.
  const isActive = (to: string) =>
    to === "/" ? pathname === "/" || pathname.startsWith("/organizations/") || pathname.startsWith("/templates/") : pathname.startsWith(to);

  return (
    <div className="shell">
      <nav className="nav" aria-label={t("nav.label")}>
        <div className="brand">
          <img src="/portal/favicon.svg" alt="" />
          <span>
            <b>SignetMail</b> <span className="beta-chip">{t("app.beta")}</span>
          </span>
        </div>
        {links.map((link) => (
          <Link key={link.to} to={link.to} className={`nav-link${isActive(link.to) ? " active" : ""}`}>
            {link.icon}
            {link.label}
          </Link>
        ))}
        <div className="nav-section">{t("nav.admin")}</div>
        {adminLinks.map((link) => (
          <Link key={link.to} to={link.to} className={`nav-link${isActive(link.to) ? " active" : ""}`}>
            {link.icon}
            {link.label}
            {"badge" in link && link.badge ? <span className="nav-badge">{link.badge}</span> : null}
          </Link>
        ))}
        <div className="nav-spacer" />
        <a className="nav-link" href="https://github.com/AljazEferl/signetmail-releases/discussions" target="_blank" rel="noopener noreferrer">
          <ChatMultipleRegular />
          {t("app.feedback")}
        </a>
        <div className="nav-user">
          <Caption1>{me.displayName}</Caption1>
          <Caption1 className="muted">
            {me.upn}
            {me.isOwner ? ` · ${t(roleLabelKeys.Owner)}` : ""}
            {auth.mode === "dev" ? ` · ${t("app.devSession")}` : ""}
          </Caption1>
          <Button size="small" appearance="subtle" icon={<ArrowExitRegular />} onClick={() => void auth.signOut().then(() => window.location.assign("/portal/"))}>
            {t("app.signOut")}
          </Button>
          <LanguageSwitcher />
        </div>
      </nav>
      <main className="main">
        {me.groupsOverage && (
          <MessageBar intent="warning">
            <MessageBarBody>{t("app.groupsOverage")}</MessageBarBody>
          </MessageBar>
        )}
        <ConsentBanner />
        <LicenseBanner />
        <LicenseDialogs />
        {children}
      </main>
    </div>
  );
}

/** Opozorilo ob preizkusu, izteku ali prekoračitvi; v normalnem stanju ničesar ne prikaže. */
/**
 * Obvezna okna ob odprtju portala:
 *  - nad brezplačno mejo (Community) se opozorilo pokaže ob vsakem odprtju in ga je treba zapreti ročno (ne zaklene nič),
 *  - lastnik se mora ob prvem odprtju odločiti o anonimni statistiki (dnevno pošiljanje ID namestitve, različice in razpona uporabnikov).
 */
function LicenseDialogs() {
  const { api, me } = usePortal();
  const { t } = useI18n();
  const [license, setLicense] = useState<License | null>(null);
  const [acknowledged, setAcknowledged] = useState(false);
  const [telemetry, setTelemetry] = useState<string>("hidden");

  useEffect(() => {
    api
      .license()
      .then(setLicense)
      .catch(() => setLicense(null));
    if (me.isOwner) {
      api
        .telemetryStatus()
        .then((s) => setTelemetry(s.available ? s.consent : "hidden"))
        .catch(() => setTelemetry("hidden"));
    }
  }, [api, me.isOwner]);

  const overFree = license !== null && license.kind === "Community" && license.overLimit;
  const accept = () => {
    setTelemetry("granted");
    void api.setTelemetry(true).catch(() => undefined);
  };

  return (
    <>
      <Dialog open={overFree && !acknowledged} modalType="alert">
        <DialogSurface>
          <DialogBody>
            <DialogTitle>{t("license.overDialog.title")}</DialogTitle>
            <DialogContent>{t("license.overCommunity")}</DialogContent>
            <DialogActions>
              <Button appearance="primary" onClick={() => setAcknowledged(true)}>
                {t("license.overDialog.ok")}
              </Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
      <Dialog open={telemetry === "unset" && (!overFree || acknowledged)} modalType="alert">
        <DialogSurface>
          <DialogBody>
            <DialogTitle>{t("telemetry.title")}</DialogTitle>
            <DialogContent>
              {t("telemetry.body")}{" "}
              <a href="/docs/licensing.html" target="_blank" rel="noreferrer">
                {t("telemetry.terms")}
              </a>
            </DialogContent>
            <DialogActions>
              <Button appearance="primary" onClick={accept}>
                {t("telemetry.yes")}
              </Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
    </>
  );
}

function LicenseBanner() {
  const { api } = usePortal();
  const { t } = useI18n();
  const [license, setLicense] = useState<License | null>(null);
  const { pathname } = useLocation();

  useEffect(() => {
    api
      .license()
      .then(setLicense)
      .catch(() => setLicense(null));
  }, [api, pathname]);

  if (!license) return null;
  let text: string | null = null;
  let intent: "warning" | "error" = "warning";
  if (license.state === "Expired") {
    text = t("license.banner.expired");
    intent = "error";
  } else if (license.state === "Grace") {
    text = t("license.banner.grace", { days: Math.max(0, license.graceDays + (license.daysLeft ?? 0)) });
  } else if (license.overLimit) {
    text = t("license.banner.over");
  } else if (license.builtInTrial && license.daysLeft !== null) {
    text = t("license.banner.trial", { days: license.daysLeft });
  } else if (!license.builtInTrial && license.daysLeft !== null && license.daysLeft <= 30) {
    text = t("license.banner.ending", { days: license.daysLeft });
  }

  if (!text || pathname === "/license") return null;
  return (
    <MessageBar intent={intent} style={{ marginBottom: 12 }}>
      <MessageBarBody>
        {text} <Link to="/license">{t("license.banner.action")}</Link>
      </MessageBarBody>
    </MessageBar>
  );
}

function GoogleSignInButton({ auth, onSignedIn }: { auth: AuthClient; onSignedIn: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  const [error, setError] = useState<string | null>(null);
  const done = useRef(onSignedIn);
  done.current = onSignedIn;
  useEffect(() => {
    if (ref.current) auth.renderSignInButton?.(ref.current, () => done.current()).catch((e: unknown) => setError(errorText(e)));
  }, [auth]);
  return (
    <>
      <div ref={ref} data-testid="google-signin" />
      {error && (
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
      )}
    </>
  );
}

function LoginPage({ auth, onSignedIn }: { auth: AuthClient; onSignedIn: () => void }) {
  const { t } = useI18n();
  const [upn, setUpn] = useState("");
  const [error, setError] = useState<string | null>(null);

  const signIn = async () => {
    try {
      await auth.signIn(upn);
      if (auth.mode === "dev") onSignedIn();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <div className="login">
      <div className="login-form">
        <div className="brand">
          <img src="/portal/favicon.svg" alt="" />
          <Title2>SignetMail</Title2>
        </div>
        <h1 className="login-headline">{t("app.login.headline")}</h1>
        <p className="login-lead">{t("app.login.lead")}</p>
      {auth.mode === "entra" && (
        <Button appearance="primary" size="large" className="login-button" icon={<MicrosoftMark />} onClick={() => void signIn()}>
          {t("app.login.entra")}
        </Button>
      )}
      {auth.mode === "google" && <GoogleSignInButton auth={auth} onSignedIn={onSignedIn} />}
      {auth.mode === "dev" && (
        <form
          className="stack"
          onSubmit={(e) => {
            e.preventDefault();
            void signIn();
          }}
        >
          <MessageBar intent="warning">
            <MessageBarBody>{t("app.login.devWarning")}</MessageBarBody>
          </MessageBar>
          <Field label={t("app.login.upn")}>
            <Input value={upn} onChange={(_, d) => setUpn(d.value)} type="email" placeholder="name@company.com" />
          </Field>
          <Button appearance="primary" type="submit">
            {t("app.login.submit")}
          </Button>
        </form>
      )}
      {auth.mode === "none" && (
        <MessageBar intent="error">
          <MessageBarBody>{t("app.login.notConfigured")}</MessageBarBody>
        </MessageBar>
      )}
      {error && (
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
      )}
        <div className="login-foot">
          <span>{t("app.login.beta")}</span>
          <LanguageSwitcher />
        </div>
      </div>
      <LoginSample caption={t("app.login.sample")} name={t("app.login.sampleName")} title={t("app.login.sampleTitle")} email={t("app.login.sampleEmail")} phone={t("app.login.samplePhone")} />
    </div>
  );
}

/** Znak Microsoft ob gumbu za prijavo: prepoznaven brez branja. */
function MicrosoftMark() {
  return (
    <svg viewBox="0 0 23 23" width="17" height="17" aria-hidden="true">
      <rect width="10" height="10" x="1" y="1" fill="#f25022" />
      <rect width="10" height="10" x="12" y="1" fill="#7fba00" />
      <rect width="10" height="10" x="1" y="12" fill="#00a4ef" />
      <rect width="10" height="10" x="12" y="12" fill="#ffb900" />
    </svg>
  );
}

/**
 * Desna polovica prijavne strani: primer podpisa, ki ga orodje izdela.
 * Prvo, kar skrbnik vidi, je torej rezultat, ne obrazec. Podatki so izmišljeni.
 * Na ozkih zaslonih je skrita (glej .login-sample v styles.css).
 */
function LoginSample({ caption, name, title, email, phone }: { caption: string; name: string; title: string; email: string; phone: string }) {
  return (
    <aside className="login-sample" aria-hidden="true">
      <div className="login-card">
        <div className="login-card-name">{name}</div>
        <div className="login-card-title">{title}</div>
        <div className="login-card-rule" />
        <div className="login-card-company">
          <img src="/portal/favicon.svg" alt="" />
          SignetMail
        </div>
        <div className="login-card-contact">
          {email}
          <br />
          {phone} &nbsp;<span>signetmail.si</span>
        </div>
      </div>
      <p className="login-sample-caption">{caption}</p>
    </aside>
  );
}
