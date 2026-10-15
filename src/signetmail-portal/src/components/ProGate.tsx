import { MessageBar, MessageBarBody, MessageBarTitle } from "@fluentui/react-components";
import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { useI18n } from "../i18n";
import { usePortal } from "../lib/context";
import type { License } from "../lib/types";

/** Ali so funkcije Pro na voljo (nad brezplačno mejo brez licence niso). Med nalaganjem: da. */
export function useProFeatures(): { pro: boolean; license: License | null } {
  const { api } = usePortal();
  const [license, setLicense] = useState<License | null>(null);
  useEffect(() => {
    api
      .license()
      .then(setLicense)
      .catch(() => setLicense(null));
  }, [api]);
  return { pro: license?.proFeatures ?? true, license };
}

/** Obvestilo, da je funkcija Pro zaklenjena, s povezavo na stran Licenca. */
export function ProNotice({ license }: { license: License | null }) {
  const { t } = useI18n();
  return (
    <MessageBar intent="warning" layout="multiline" style={{ marginBottom: 16 }}>
      <MessageBarBody>
        <MessageBarTitle>{t("pro.title")}</MessageBarTitle>
        {t("pro.body", { users: license?.freeUsers ?? 50 })} <Link to="/license">{t("pro.action")}</Link>
      </MessageBarBody>
    </MessageBar>
  );
}

/** Ovije stran Pro: brez licence nad mejo pokaže obvestilo namesto vsebine (in ne kliče API-ja). */
export function ProGate({ title, children }: { title: string; children: ReactNode }) {
  const { pro, license } = useProFeatures();
  if (pro) return <>{children}</>;
  return (
    <div className="page">
      <div className="page-header">
        <h1>{title}</h1>
      </div>
      <ProNotice license={license} />
    </div>
  );
}
