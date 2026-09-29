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
import { ConfirmDialog, PersonPicker } from "../components/common";
import { useLoad, usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree, formatDate, roleDescriptions, roleLabels } from "../lib/roles";
import type { AccessEntry, PortalRole, ScopeType, TemplateSummary } from "../lib/types";

export function AccessPage() {
  const { api, organizations, me, notify, fail } = usePortal();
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
      .then((list) => setTemplates(list.filter((t) => atLeast(t.role, "Admin"))))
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
      notify(`Dostop dodeljen: ${principal}`);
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
          <h1>Dostopi</h1>
          <Caption1 className="muted">
            Vloga na organizaciji velja tudi za vse podrejene organizacije. Vloga na podpisu velja samo za ta podpis.
          </Caption1>
        </div>
      </div>

      <div className="panel panel-pad stack" style={{ marginBottom: 20 }}>
        <div className="row">
          <Field label="Obseg">
            <Select value={scopeType} onChange={(_, d) => setScope(d.value as ScopeType, d.value === "Organization" ? (administered[0]?.id ?? null) : null)}>
              {me.isOwner && <option value="Global">Celoten sistem</option>}
              <option value="Organization">Organizacija</option>
              <option value="Template">Posamezen podpis</option>
            </Select>
          </Field>
          {scopeType === "Organization" && (
            <Field label="Organizacija" style={{ minWidth: 260 }}>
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
              <Field label="Organizacija" style={{ minWidth: 220 }}>
                <Select value={templateOrg} onChange={(_, d) => setTemplateOrg(d.value)}>
                  {organizations.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.name}
                    </option>
                  ))}
                </Select>
              </Field>
              <Field label="Podpis" style={{ minWidth: 220 }}>
                <Select value={scopeId ?? ""} onChange={(_, d) => setScope("Template", d.value)}>
                  <option value="">Izberite …</option>
                  {templates.map((t) => (
                    <option key={t.id} value={t.id}>
                      {t.name}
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
            <Subtitle2>Dodeli dostop</Subtitle2>
            <div className="row">
              <div style={{ flex: 2, minWidth: 260 }}>
                <PersonPicker
                  value={principal}
                  onChange={(upn, user) => {
                    setPrincipal(upn);
                    setDisplayName(user?.displayName ?? null);
                  }}
                  placeholder="UPN ali ime iz imenika"
                />
              </div>
              <Field label="Vloga" style={{ minWidth: 160 }}>
                <Select value={role} onChange={(_, d) => setRole(d.value as PortalRole)}>
                  {allowedRoles.map((r) => (
                    <option key={r} value={r}>
                      {roleLabels[r]}
                    </option>
                  ))}
                </Select>
              </Field>
              <Button appearance="primary" icon={<AddRegular />} disabled={!principal} onClick={() => void grant()}>
                Dodeli
              </Button>
            </div>
            <Caption1 className="muted">{role !== "None" && roleDescriptions[role as Exclude<PortalRole, "None">]}</Caption1>
          </div>

          {entries.loading && <Spinner />}
          {entries.error && (
            <MessageBar intent="error">
              <MessageBarBody>{entries.error}</MessageBarBody>
            </MessageBar>
          )}
          {entries.data?.length === 0 && <Body1 className="muted">Na tem obsegu ni dodeljenih dostopov.</Body1>}
          {entries.data && entries.data.length > 0 && (
            <div className="panel">
              <table className="simple">
                <thead>
                  <tr>
                    <th>Oseba</th>
                    <th>Vloga</th>
                    <th>Dodelil</th>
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
                      <td>{roleLabels[entry.role]}</td>
                      <td>
                        {entry.createdBy}
                        <Caption1 className="muted" style={{ display: "block" }}>
                          {formatDate(entry.createdUtc)}
                        </Caption1>
                      </td>
                      <td style={{ textAlign: "right" }}>
                        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={`Odvzemi ${entry.principal}`} onClick={() => setRevoking(entry)} />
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
        title="Odvzemi dostop?"
        danger
        confirmLabel="Odvzemi"
        onCancel={() => setRevoking(null)}
        onConfirm={() => {
          const entry = revoking!;
          setRevoking(null);
          api
            .revoke(entry.id)
            .then(() => {
              notify("Dostop odvzet");
              entries.reload();
            })
            .catch(fail);
        }}
      >
        {revoking?.principal} izgubi vlogo {revoking && roleLabels[revoking.role]} na tem obsegu.
      </ConfirmDialog>
    </div>
  );
}
