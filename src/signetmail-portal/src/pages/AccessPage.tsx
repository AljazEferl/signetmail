import {
  Body1,
  Button,
  Caption1,
  Field,
  MessageBar,
  MessageBarBody,
  Select,
  Spinner,
  Subtitle2,
} from "@fluentui/react-components";
import { AddRegular, DeleteRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useI18n, type MessageKey } from "../i18n";
import { ConfirmDialog, PersonPicker } from "../components/common";
import { useLoad, usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree, roleDescriptionKeys, roleLabelKeys } from "../lib/roles";
import type { AccessEntry, PortalRole, ScopeType, TemplateSummary } from "../lib/types";

const ROLES: Exclude<PortalRole, "None">[] = ["Viewer", "Editor", "Admin", "Owner"];

/** Kaj lahko posamezna vloga: vrstice po minimalni vlogi, ki jo zahteva dejanje. */
const CAPABILITIES: { key: MessageKey; min: Exclude<PortalRole, "None"> }[] = [
  { key: "access.matrix.view", min: "Viewer" },
  { key: "access.matrix.edit", min: "Editor" },
  { key: "access.matrix.campaign", min: "Editor" },
  { key: "access.matrix.publish", min: "Admin" },
  { key: "access.matrix.rules", min: "Admin" },
  { key: "access.matrix.access", min: "Admin" },
  { key: "access.matrix.top", min: "Owner" },
];

export function RoleMatrix() {
  const { t } = useI18n();
  return (
    <div className="panel panel-pad stack">
      <Subtitle2>{t("access.matrix.title")}</Subtitle2>
      <table className="simple" aria-label={t("access.matrix.title")}>
        <thead>
          <tr>
            <th>{t("access.matrix.role")}</th>
            {ROLES.map((r) => (
              <th key={r} style={{ textAlign: "center" }}>
                {t(roleLabelKeys[r])}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {CAPABILITIES.map((c) => (
            <tr key={c.key}>
              <td>{t(c.key)}</td>
              {ROLES.map((r) => {
                const allowed = atLeast(r, c.min);
                return (
                  <td key={r} style={{ textAlign: "center" }} aria-label={allowed ? t("access.matrix.yes") : t("access.matrix.no")}>
                    {allowed ? "✓" : "–"}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function AccessPage() {
  const { api, organizations, me, notify, fail } = usePortal();
  const { t, formatDateTime } = useI18n();
  const [params, setParams] = useSearchParams();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin"));

  const scopeType = (params.get("scopeType") as ScopeType | null) ?? (me.isOwner ? "Global" : "Organization");
  const scopeId = params.get("scopeId") ?? (scopeType === "Organization" ? (administered[0]?.id ?? null) : null);
  const [templateOrg, setTemplateOrg] = useState<string>("");
  const [templates, setTemplates] = useState<TemplateSummary[]>([]);

  const setScope = (type: ScopeType, id: string | null) => {
    const next = new URLSearchParams({ scopeType: type });
    if (id) next.set("scopeId", id);
    setParams(next);
  };

  // Za obseg "podpis": najprej organizacija, nato podpis v njej.
  useEffect(() => {
    if (scopeType !== "Template") return;
    const org = templateOrg || organizations.find((o) => o.templateCount > 0)?.id || "";
    if (!templateOrg && org) setTemplateOrg(org);
    if (!org) return;
    api
      .templates(org)
      .then((list) => setTemplates(list.filter((tpl) => atLeast(tpl.role, "Admin"))))
      .catch(() => setTemplates([]));
  }, [api, organizations, scopeType, templateOrg]);

  const entries = useLoad(
    () => (scopeType === "Global" || scopeId ? api.access(scopeType, scopeId) : Promise.resolve([] as AccessEntry[])),
    [scopeType, scopeId],
  );

  const allowedRoles: PortalRole[] = scopeType === "Global" ? ["Viewer", "Editor", "Admin", "Owner"] : ["Viewer", "Editor", "Admin"];
  const [principal, setPrincipal] = useState("");
  const [displayName, setDisplayName] = useState<string | null>(null);
  const [role, setRole] = useState<PortalRole>("Editor");
  const [revoking, setRevoking] = useState<AccessEntry | null>(null);

  const grant = async () => {
    try {
      await api.grant({ principal, role, scopeType, scopeId: scopeType === "Global" ? null : scopeId, displayName });
      notify(t("access.toast.granted", { principal }));
      setPrincipal("");
      setDisplayName(null);
      entries.reload();
    } catch (error) {
      fail(error);
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("access.title")}</h1>
          <Caption1 className="muted">
            {t("access.intro")}
          </Caption1>
        </div>
      </div>

      <div className="panel panel-pad stack" style={{ marginBottom: 20 }}>
        <div className="row">
          <Field label={t("access.scope")}>
            <Select value={scopeType} onChange={(_, d) => setScope(d.value as ScopeType, d.value === "Organization" ? (administered[0]?.id ?? null) : null)}>
              {me.isOwner && <option value="Global">{t("access.scope.global")}</option>}
              <option value="Organization">{t("access.scope.organization")}</option>
              <option value="Template">{t("access.scope.template")}</option>
            </Select>
          </Field>
          {scopeType === "Organization" && (
            <Field label={t("access.organization")} style={{ minWidth: 260 }}>
              <Select value={scopeId ?? ""} onChange={(_, d) => setScope("Organization", d.value)}>
                {administered.map((o) => (
                  <option key={o.id} value={o.id}>
                    {"  ".repeat(o.depth)}
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
          )}
          {scopeType === "Template" && (
            <>
              <Field label={t("access.organization")} style={{ minWidth: 220 }}>
                <Select value={templateOrg} onChange={(_, d) => setTemplateOrg(d.value)}>
                  {organizations.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.name}
                    </option>
                  ))}
                </Select>
              </Field>
              <Field label={t("access.signature")} style={{ minWidth: 220 }}>
                <Select value={scopeId ?? ""} onChange={(_, d) => setScope("Template", d.value)}>
                  <option value="">{t("access.select")}</option>
                  {templates.map((tpl) => (
                    <option key={tpl.id} value={tpl.id}>
                      {tpl.name}
                    </option>
                  ))}
                </Select>
              </Field>
            </>
          )}
        </div>
      </div>

      {(scopeType === "Global" || scopeId) && (
        <div className="stack">
          <div className="panel panel-pad stack">
            <Subtitle2>{t("access.grantTitle")}</Subtitle2>
            <div className="row">
              <div style={{ flex: 2, minWidth: 260 }}>
                <PersonPicker
                  value={principal}
                  onChange={(upn, user) => {
                    setPrincipal(upn);
                    setDisplayName(user?.displayName ?? null);
                  }}
                  placeholder={t("access.principalPlaceholder")}
                />
              </div>
              <Field label={t("access.role")} style={{ minWidth: 160 }}>
                <Select value={role} onChange={(_, d) => setRole(d.value as PortalRole)}>
                  {allowedRoles.map((r) => (
                    <option key={r} value={r}>
                      {t(roleLabelKeys[r])}
                    </option>
                  ))}
                </Select>
              </Field>
              <Button appearance="primary" icon={<AddRegular />} disabled={!principal} onClick={() => void grant()}>
                {t("access.grant")}
              </Button>
            </div>
            <Caption1 className="muted">{role !== "None" && t(roleDescriptionKeys[role as Exclude<PortalRole, "None">])}</Caption1>
            <Caption1 className="muted">{t("access.groupHint")}</Caption1>
          </div>
          <RoleMatrix />

          {entries.loading && <Spinner />}
          {entries.error && (
            <MessageBar intent="error">
              <MessageBarBody>{entries.error}</MessageBarBody>
            </MessageBar>
          )}
          {entries.data?.length === 0 && <Body1 className="muted">{t("access.empty")}</Body1>}
          {entries.data && entries.data.length > 0 && (
            <div className="panel">
              <table className="simple">
                <thead>
                  <tr>
                    <th>{t("access.col.person")}</th>
                    <th>{t("access.col.role")}</th>
                    <th>{t("access.col.grantedBy")}</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {entries.data.map((entry) => (
                    <tr key={entry.id}>
                      <td>
                        {entry.displayName ?? entry.principal}
                        {entry.displayName && (
                          <Caption1 className="muted" style={{ display: "block" }}>
                            {entry.principal}
                          </Caption1>
                        )}
                      </td>
                      <td>{t(roleLabelKeys[entry.role])}</td>
                      <td>
                        {entry.createdBy}
                        <Caption1 className="muted" style={{ display: "block" }}>
                          {formatDateTime(entry.createdUtc)}
                        </Caption1>
                      </td>
                      <td style={{ textAlign: "right" }}>
                        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={t("access.revokeAria", { principal: entry.principal })} onClick={() => setRevoking(entry)} />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      <ConfirmDialog
        open={revoking !== null}
        title={t("access.revokeTitle")}
        danger
        confirmLabel={t("access.revoke")}
        onCancel={() => setRevoking(null)}
        onConfirm={() => {
          const entry = revoking!;
          setRevoking(null);
          api
            .revoke(entry.id)
            .then(() => {
              notify(t("access.toast.revoked"));
              entries.reload();
            })
            .catch(fail);
        }}
      >
        {revoking && t("access.revokeBody", { principal: revoking.principal, role: t(roleLabelKeys[revoking.role]) })}
      </ConfirmDialog>
    </div>
  );
}
