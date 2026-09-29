import { Body1, Button, Caption1, Field, Input, MessageBar, MessageBarBody, Spinner, Title2 } from "@fluentui/react-components";
import {
  ArrowExitRegular,
  BuildingMultipleRegular,
  DocumentSignatureRegular,
  FlowRegular,
  HistoryRegular,
  PersonKeyRegular,
  PersonSearchRegular,
} from "@fluentui/react-icons";
import { useEffect, useState, type ReactNode } from "react";
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation } from "react-router-dom";
import { PortalApi } from "./lib/api";
import type { AuthClient } from "./lib/auth";
import { PortalProvider, errorText, usePortal } from "./lib/context";
import { roleLabels } from "./lib/roles";
import type { Me } from "./lib/types";
import { AccessPage } from "./pages/AccessPage";
import { AuditPage } from "./pages/AuditPage";
import { CheckPage } from "./pages/CheckPage";
import { EditorPage } from "./pages/EditorPage";
import { OrganizationsPage } from "./pages/OrganizationsPage";
import { RulesPage } from "./pages/RulesPage";
import { SignaturesPage } from "./pages/SignaturesPage";

export function App({ auth }: { auth: AuthClient }) {
  const [me, setMe] = useState<Me | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [signedIn, setSignedIn] = useState(auth.account !== null);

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
        <Button onClick={() => void auth.signOut().then(() => window.location.reload())}>Odjava</Button>
      </Centered>
    );
  }

  if (!me) {
    return (
      <Centered>
        <Spinner label="Nalagam …" />
      </Centered>
    );
  }

  if (!me.hasAnyAccess) {
    return (
      <Centered>
        <Title2>Nimate dostopa</Title2>
        <Body1>
          Prijavljeni ste kot <b>{me.upn}</b>, vendar nimate nobene vloge v portalu SignetMail. Za dostop prosite lastnika ali
          admina svoje organizacije.
        </Body1>
        <Button icon={<ArrowExitRegular />} onClick={() => void auth.signOut().then(() => window.location.reload())}>
          Odjava
        </Button>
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
  const { pathname } = useLocation();
  const links = [
    { to: "/", label: "Podpisi", icon: <DocumentSignatureRegular /> },
    { to: "/rules", label: "Pravila", icon: <FlowRegular /> },
    { to: "/check", label: "Kdo dobi kateri podpis", icon: <PersonSearchRegular /> },
    { to: "/structure", label: "Organizacije", icon: <BuildingMultipleRegular /> },
    { to: "/access", label: "Dostopi", icon: <PersonKeyRegular /> },
    { to: "/audit", label: "Revizijska sled", icon: <HistoryRegular /> },
  ];
  // "Podpisi" ostane izbrana tudi pri izbrani organizaciji in v urejevalniku podpisa.
  const isActive = (to: string) =>
    to === "/" ? pathname === "/" || pathname.startsWith("/organizations/") || pathname.startsWith("/templates/") : pathname.startsWith(to);

  return (
    <div className="shell">
      <nav className="nav" aria-label="Glavna navigacija">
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
        <div className="nav-spacer" />
        <div className="nav-user">
          <Caption1>{me.displayName}</Caption1>
          <Caption1 className="muted">
            {me.upn}
            {me.isOwner ? ` · ${roleLabels.Owner}` : ""}
            {auth.mode === "dev" ? " · razvojna prijava" : ""}
          </Caption1>
          <Button size="small" appearance="subtle" icon={<ArrowExitRegular />} onClick={() => void auth.signOut().then(() => window.location.assign("/portal/"))}>
            Odjava
          </Button>
        </div>
      </nav>
      <main className="main">{children}</main>
    </div>
  );
}

function LoginPage({ auth, onSignedIn }: { auth: AuthClient; onSignedIn: () => void }) {
  const [upn, setUpn] = useState("ana.novak@primer.si");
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
      <Body1>Upravljanje e-poštnih podpisov za vse organizacije na enem mestu.</Body1>
      {auth.mode === "entra" && (
        <Button appearance="primary" size="large" onClick={() => void signIn()}>
          Prijava z Microsoft Entra ID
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
            <MessageBarBody>Razvojna prijava brez gesla — deluje samo, ko API teče v okolju Development.</MessageBarBody>
          </MessageBar>
          <Field label="Prijavi se kot (UPN)">
            <Input value={upn} onChange={(_, d) => setUpn(d.value)} type="email" />
          </Field>
          <Button appearance="primary" type="submit">
            Prijava
          </Button>
        </form>
      )}
      {auth.mode === "none" && (
        <MessageBar intent="error">
          <MessageBarBody>Prijava ni nastavljena. Nastavite SignetMail:Portal:ClientId, TenantId in ApiScope.</MessageBarBody>
        </MessageBar>
      )}
      {error && (
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
      )}
    </div>
  );
}
