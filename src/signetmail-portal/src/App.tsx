import { Body1, Button, Caption1, Field, Input, MessageBar, MessageBarBody, Spinner, Title2 } from "@fluentui/react-components";
import {
  ArrowExitRegular,
  BuildingMultipleRegular,
  DocumentSignatureRegular,
  FlowRegular,
  MegaphoneRegular,
  HistoryRegular,
  PersonKeyRegular,
  PersonSearchRegular,
} from "@fluentui/react-icons";
import { useEffect, useState, type ReactNode } from "react";
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from "react-router-dom";
import { LanguageSwitcher } from "./components/LanguageSwitcher";
import { useI18n } from "./i18n";
import { PortalApi } from "./lib/api";
import type { AuthClient } from "./lib/auth";
import { PortalProvider, errorText, usePortal } from "./lib/context";
import { roleLabelKeys } from "./lib/roles";
import type { Me } from "./lib/types";
import { AccessPage } from "./pages/AccessPage";
import { AuditPage } from "./pages/AuditPage";
import { CheckPage } from "./pages/CheckPage";
import { EditorPage } from "./pages/EditorPage";
import { OrganizationsPage } from "./pages/OrganizationsPage";
import { CampaignsPage } from "./pages/CampaignsPage";
import { RulesPage } from "./pages/RulesPage";
import { SignaturesPage } from "./pages/SignaturesPage";

export function App({ auth }: { auth: AuthClient }) {
  const [me, setMe] = useState<Me | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [signedIn, setSignedIn] = useState(auth.account !== null);
  const { t } = useI18n();

  useEffect(() => {
    if (!signedIn) return;
    new PortalApi(auth)
      .me()
      .then(setMe)
      .catch((e: unknown) => setError(errorText(e)));
  }, [auth, signedIn]);

  if (!signedIn) {
    return <LoginPage auth={auth} onSignedIn={() => setSignedIn(true)} />;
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
            <Route path="/structure" element={<OrganizationsPage />} />
            <Route path="/access" element={<AccessPage />} />
            <Route path="/audit" element={<AuditPage />} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </Shell>
      </BrowserRouter>
    </PortalProvider>
  );
}

function Centered({ children }: { children: ReactNode }) {
  return <div className="login">{children}</div>;
}

function Shell({ children }: { children: ReactNode }) {
  const { me, auth } = usePortal();
  const { t } = useI18n();
  const { pathname } = useLocation();
  const links = [
    { to: "/", label: t("nav.signatures"), icon: <DocumentSignatureRegular /> },
    { to: "/rules", label: t("nav.rules"), icon: <FlowRegular /> },
    { to: "/campaigns", label: t("nav.campaigns"), icon: <MegaphoneRegular /> },
  ];
  const adminLinks = [
    { to: "/check", label: t("nav.check"), icon: <PersonSearchRegular /> },
    { to: "/structure", label: t("nav.organizations"), icon: <BuildingMultipleRegular /> },
    { to: "/access", label: t("nav.access"), icon: <PersonKeyRegular /> },
    { to: "/audit", label: t("nav.audit"), icon: <HistoryRegular /> },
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
            <b>SignetMail</b>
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
          </Link>
        ))}
        <div className="nav-spacer" />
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
        {children}
      </main>
    </div>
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
    <div className="login panel">
      <div className="brand">
        <img src="/portal/favicon.svg" alt="" />
        <Title2>SignetMail</Title2>
      </div>
      <Body1>{t("app.tagline")}</Body1>
      {auth.mode === "entra" && (
        <Button appearance="primary" size="large" onClick={() => void signIn()}>
          {t("app.login.entra")}
        </Button>
      )}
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
      <LanguageSwitcher />
    </div>
  );
}
