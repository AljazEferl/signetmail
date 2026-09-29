import {
  Badge,
  Body1,
  Button,
  Caption1,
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
  Select,
  Spinner,
  SpinButton,
  Switch,
} from "@fluentui/react-components";
import { AddRegular, DeleteRegular, EditRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { ConfirmDialog } from "../components/common";
import { useLoad, usePortal } from "../lib/context";
import { ancestors, atLeast, buildTree, flattenTree } from "../lib/roles";
import type { Rule, RuleInput, TemplateSummary } from "../lib/types";

function criteria(rule: Rule): string {
  const parts = [
    rule.companyName && `podjetje = ${rule.companyName}`,
    rule.department && `oddelek = ${rule.department}`,
    rule.upnSuffix && `e-pošta konča z ${rule.upnSuffix}`,
  ].filter(Boolean);
  return parts.length ? parts.join(" in ") : "vsi uporabniki";
}

export function RulesPage() {
  const { api, organizations, notify, fail } = usePortal();
  const rules = useLoad(() => api.rules(), []);
  const [editing, setEditing] = useState<Rule | "new" | null>(null);
  const [deleting, setDeleting] = useState<Rule | null>(null);
  const canCreate = organizations.some((o) => atLeast(o.role, "Admin"));

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Pravila</h1>
          <Caption1 className="muted">
            Pravila se preverjajo od najmanjše prioritete navzgor; velja prvo, ki se ujema in ima objavljen podpis.
          </Caption1>
        </div>
        {canCreate && (
          <Button appearance="primary" icon={<AddRegular />} onClick={() => setEditing("new")}>
            Novo pravilo
          </Button>
        )}
      </div>

      {rules.loading && <Spinner />}
      {rules.error && (
        <MessageBar intent="error">
          <MessageBarBody>{rules.error}</MessageBarBody>
        </MessageBar>
      )}
      {rules.data?.length === 0 && <Body1 className="muted">Ni pravil, ki bi jih lahko videli.</Body1>}

      {rules.data && rules.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th style={{ width: 90 }}>Prioriteta</th>
                <th>Kdo</th>
                <th>Podpis</th>
                <th>Podatki organizacije</th>
                <th>Stanje</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {rules.data.map((rule) => (
                <tr key={rule.id}>
                  <td>{rule.priority}</td>
                  <td>
                    {criteria(rule)}
                    {rule.description && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {rule.description}
                      </Caption1>
                    )}
                  </td>
                  <td>{rule.templateName}</td>
                  <td>{rule.organizationName}</td>
                  <td>
                    <Badge appearance="tint" color={rule.enabled ? "success" : "subtle"}>
                      {rule.enabled ? "Vklopljeno" : "Izklopljeno"}
                    </Badge>
                  </td>
                  <td style={{ textAlign: "right", whiteSpace: "nowrap" }}>
                    {rule.canEdit && (
                      <>
                        <Button size="small" appearance="subtle" icon={<EditRegular />} aria-label="Uredi" onClick={() => setEditing(rule)} />
                        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label="Izbriši" onClick={() => setDeleting(rule)} />
                      </>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <RuleDialog
        rule={editing}
        onClose={() => setEditing(null)}
        onSaved={() => {
          setEditing(null);
          rules.reload();
        }}
      />
      <ConfirmDialog
        open={deleting !== null}
        title="Izbriši pravilo?"
        danger
        confirmLabel="Izbriši"
        onCancel={() => setDeleting(null)}
        onConfirm={() => {
          const rule = deleting!;
          setDeleting(null);
          api
            .deleteRule(rule.id)
            .then(() => {
              notify("Pravilo izbrisano");
              rules.reload();
            })
            .catch(fail);
        }}
      >
        Uporabniki, ki jih pokriva to pravilo ({deleting && criteria(deleting)}), bodo dobili podpis po naslednjem ujemajočem pravilu.
      </ConfirmDialog>
    </div>
  );
}

function RuleDialog({ rule, onClose, onSaved }: { rule: Rule | "new" | null; onClose: () => void; onSaved: () => void }) {
  const { api, organizations, fail, notify } = usePortal();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin"));
  const existing = rule !== "new" ? rule : null;

  const [organizationId, setOrganizationId] = useState("");
  const [templates, setTemplates] = useState<TemplateSummary[]>([]);
  const [input, setInput] = useState<RuleInput>({ templateId: "", enabled: true });

  useEffect(() => {
    if (rule === null) return;
    setOrganizationId(existing?.organizationId ?? administered[0]?.id ?? "");
    setInput(
      existing
        ? {
            templateId: existing.templateId,
            priority: existing.priority,
            enabled: existing.enabled,
            description: existing.description,
            department: existing.department,
            companyName: existing.companyName,
            upnSuffix: existing.upnSuffix,
          }
        : { templateId: "", enabled: true, priority: null },
    );
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [rule]);

  // Pravilo lahko uporabi podpis iz iste ali nadrejene organizacije.
  useEffect(() => {
    if (!organizationId) return;
    Promise.all(ancestors(organizations, organizationId).map((o) => api.templates(o.id).catch(() => [])))
      .then((lists) => setTemplates(lists.flat()))
      .catch(() => setTemplates([]));
  }, [api, organizations, organizationId]);

  const save = async () => {
    try {
      if (existing) await api.updateRule(existing.id, input);
      else await api.createRule(organizationId, input);
      notify("Pravilo shranjeno");
      onSaved();
    } catch (error) {
      fail(error);
    }
  };

  const set = (patch: Partial<RuleInput>) => setInput({ ...input, ...patch });

  return (
    <Dialog open={rule !== null} onOpenChange={(_, d) => !d.open && onClose()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{existing ? "Uredi pravilo" : "Novo pravilo"}</DialogTitle>
          <DialogContent className="stack">
            <Field label="Organizacija" hint="Njeni podatki (ime, naslov, logo …) se uporabijo v podpisu.">
              <Select value={organizationId} disabled={!!existing} onChange={(_, d) => setOrganizationId(d.value)}>
                {administered.map((o) => (
                  <option key={o.id} value={o.id}>
                    {"  ".repeat(o.depth)}
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field label="Podpis" required>
              <Select value={input.templateId} onChange={(_, d) => set({ templateId: d.value })}>
                <option value="">Izberite …</option>
                {templates.map((t) => (
                  <option key={t.id} value={t.id}>
                    {t.name}
                    {t.status !== "Live" ? " (ni objavljen)" : ""}
                  </option>
                ))}
              </Select>
            </Field>
            <Caption1 className="muted">Kdo dobi ta podpis (prazna polja = vsi):</Caption1>
            <div className="row">
              <Field label="Podjetje (companyName)" style={{ flex: 1 }}>
                <Input value={input.companyName ?? ""} onChange={(_, d) => set({ companyName: d.value })} />
              </Field>
              <Field label="Oddelek" style={{ flex: 1 }}>
                <Input value={input.department ?? ""} onChange={(_, d) => set({ department: d.value })} />
              </Field>
            </div>
            <Field label="E-pošta se konča z" hint="npr. @primer.si ali celoten naslov za eno osebo">
              <Input value={input.upnSuffix ?? ""} onChange={(_, d) => set({ upnSuffix: d.value })} />
            </Field>
            <div className="row">
              <Field label="Prioriteta" hint="Manjša = prej. Prazno = na konec.">
                <SpinButton
                  value={input.priority ?? null}
                  displayValue={input.priority == null ? "" : undefined}
                  min={0}
                  step={10}
                  onChange={(_, d) => {
                    const value = d.value ?? (d.displayValue ? Number.parseInt(d.displayValue, 10) : null);
                    set({ priority: value === null || Number.isNaN(value) ? null : value });
                  }}
                />
              </Field>
              <Switch label="Vklopljeno" checked={input.enabled} onChange={(_, d) => set({ enabled: d.checked })} />
            </div>
            <Field label="Opis">
              <Input value={input.description ?? ""} onChange={(_, d) => set({ description: d.value })} />
            </Field>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>Prekliči</Button>
            <Button appearance="primary" disabled={!input.templateId || !organizationId} onClick={() => void save()}>
              Shrani
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
