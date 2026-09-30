import { Body1, Caption1, Field, MessageBar, MessageBarBody, Select, Spinner } from "@fluentui/react-components";
import { useState } from "react";
import { useI18n, type MessageKey } from "../i18n";
import { en } from "../i18n/messages/audit";
import { useLoad, usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree } from "../lib/roles";

export function AuditPage() {
  const { t, formatDateTime } = useI18n();
  const { api, organizations, me } = usePortal();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin"));
  const [organizationId, setOrganizationId] = useState<string>(me.isOwner ? "" : (administered[0]?.id ?? ""));
  const audit = useLoad(() => api.audit(organizationId || null), [organizationId]);
  const actionLabel = (action: string) => {
    const key = `audit.action.${action}`;
    return key in en ? t(key as MessageKey) : action;
  };
  const names = new Map(organizations.map((o) => [o.id, o.name]));

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("audit.title")}</h1>
          <Caption1 className="muted">{t("audit.subtitle")}</Caption1>
        </div>
        <Field label={t("audit.organization")} style={{ minWidth: 240 }}>
          <Select value={organizationId} onChange={(_, d) => setOrganizationId(d.value)}>
            {me.isOwner && <option value="">{t("audit.all")}</option>}
            {administered.map((o) => (
              <option key={o.id} value={o.id}>
                {"  ".repeat(o.depth)}
                {o.name}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      {audit.loading && <Spinner />}
      {audit.error && (
        <MessageBar intent="error">
          <MessageBarBody>{audit.error}</MessageBarBody>
        </MessageBar>
      )}
      {audit.data?.length === 0 && <Body1 className="muted">{t("audit.empty")}</Body1>}
      {audit.data && audit.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th style={{ width: 150 }}>{t("audit.col.time")}</th>
                <th style={{ width: 220 }}>{t("audit.col.actor")}</th>
                <th style={{ width: 180 }}>{t("audit.col.action")}</th>
                <th>{t("audit.col.summary")}</th>
                <th style={{ width: 180 }}>{t("audit.col.organization")}</th>
              </tr>
            </thead>
            <tbody>
              {audit.data.map((entry) => (
                <tr key={entry.id}>
                  <td>{formatDateTime(entry.timestampUtc)}</td>
                  <td>{entry.actor}</td>
                  <td>{actionLabel(entry.action)}</td>
                  <td>{entry.summary}</td>
                  <td>{entry.organizationId ? (names.get(entry.organizationId) ?? "") : ""}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
