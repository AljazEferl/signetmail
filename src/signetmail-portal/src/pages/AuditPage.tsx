import { Body1, Caption1, Field, MessageBar, MessageBarBody, Select, Spinner } from "@fluentui/react-components";
import { useState } from "react";
import { useLoad, usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree, formatDate } from "../lib/roles";

const actions: Record<string, string> = {
  seed: "Začetno polnjenje",
  "organization.create": "Nova organizacija",
  "organization.update": "Organizacija spremenjena",
  "organization.delete": "Organizacija izbrisana",
  "template.create": "Nov podpis",
  "template.update": "Osnutek shranjen",
  "template.submit": "Poslano v pregled",
  "template.publish": "Objava",
  "template.disable": "Izklop",
  "template.enable": "Vklop",
  "template.restore": "Povrnitev verzije",
  "template.delete": "Podpis izbrisan",
  "rule.create": "Novo pravilo",
  "rule.update": "Pravilo spremenjeno",
  "rule.delete": "Pravilo izbrisano",
  "access.grant": "Dostop dodeljen",
  "access.revoke": "Dostop odvzet",
};

export function AuditPage() {
  const { api, organizations, me } = usePortal();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin"));
  const [organizationId, setOrganizationId] = useState<string>(me.isOwner ? "" : (administered[0]?.id ?? ""));
  const audit = useLoad(() => api.audit(organizationId || null), [organizationId]);
  const names = new Map(organizations.map((o) => [o.id, o.name]));

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Revizijska sled</h1>
          <Caption1 className="muted">Vsaka sprememba podpisov, pravil, organizacij in dostopov: kdo, kdaj in kaj.</Caption1>
        </div>
        <Field label="Organizacija" style={{ minWidth: 240 }}>
          <Select value={organizationId} onChange={(_, d) => setOrganizationId(d.value)}>
            {me.isOwner && <option value="">Vse</option>}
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
      {audit.data?.length === 0 && <Body1 className="muted">Ni zapisov.</Body1>}
      {audit.data && audit.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th style={{ width: 150 }}>Čas</th>
                <th style={{ width: 220 }}>Kdo</th>
                <th style={{ width: 180 }}>Dejanje</th>
                <th>Opis</th>
                <th style={{ width: 180 }}>Organizacija</th>
              </tr>
            </thead>
            <tbody>
              {audit.data.map((entry) => (
                <tr key={entry.id}>
                  <td>{formatDate(entry.timestampUtc)}</td>
                  <td>{entry.actor}</td>
                  <td>{actions[entry.action] ?? entry.action}</td>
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
