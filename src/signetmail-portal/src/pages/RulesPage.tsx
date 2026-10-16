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
import { AddRegular, DeleteRegular, EditRegular, ReOrderDotsVerticalRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { AudienceFields, audienceSummary } from "../components/AudienceFields";
import { ConfirmDialog } from "../components/common";
import { useI18n, type I18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import { ancestors, atLeast, buildTree, flattenTree } from "../lib/roles";
import { fromLocalInput, toLocalInput } from "../lib/schedule";
import type { Rule, RuleInput, RuleState, TemplateSummary } from "../lib/types";

export function criteria(rule: Rule, t: I18n["t"]): string {
  const parts = [
    rule.companyName && t("rules.criteria.company", { value: rule.companyName }),
    rule.department && t("rules.criteria.department", { value: rule.department }),
    rule.upnSuffix && t("rules.criteria.upnSuffix", { value: rule.upnSuffix }),
  ].filter(Boolean);
  const named = audienceSummary(rule, t);
  if (named) parts.push(named);
  return parts.length ? parts.join(t("rules.criteria.and")) : t("rules.criteria.all");
}

const stateColors: Record<RuleState, "success" | "informative" | "danger" | "subtle"> = {
  Active: "success",
  Scheduled: "informative",
  Expired: "danger",
  Disabled: "subtle",
};

/** Obdobje akcije za pod značko stanja (npr. "do 12/10/2026, 08:00"); prazno, če pravilo ni časovno omejeno. */
function windowText(rule: Rule, t: I18n["t"], formatDateTime: I18n["formatDateTime"]): string {
  if (rule.state === "Scheduled" && rule.startsUtc) return t("rules.startsOn", { date: formatDateTime(rule.startsUtc) });
  if (rule.state === "Expired" && rule.endsUtc) return t("rules.endedOn", { date: formatDateTime(rule.endsUtc) });
  if (rule.endsUtc) return t("rules.endsOn", { date: formatDateTime(rule.endsUtc) });
  return "";
}

function toInput(rule: Rule, priority: number): RuleInput {
  return {
    templateId: rule.templateId,
    priority,
    enabled: rule.enabled,
    description: rule.description,
    department: rule.department,
    companyName: rule.companyName,
    upnSuffix: rule.upnSuffix,
    people: rule.people,
    groups: rule.groups,
    startsUtc: rule.startsUtc,
    endsUtc: rule.endsUtc,
  };
}

export function RulesPage() {
  const { t, formatDateTime } = useI18n();
  const { api, organizations, notify, fail } = usePortal();
  const rules = useLoad(() => api.rules(), []);
  const [editing, setEditing] = useState<Rule | "new" | null>(null);
  const [deleting, setDeleting] = useState<Rule | null>(null);
  // Povezava iz urejevalnika podpisa ("Dodeli …") odpre novo pravilo z že izbranim podpisom.
  const [params, setParams] = useSearchParams();
  const [preset, setPreset] = useState<{ templateId: string; organizationId: string } | null>(null);
  useEffect(() => {
    const templateId = params.get("template");
    if (!templateId) return;
    setPreset({ templateId, organizationId: params.get("org") ?? "" });
    setEditing("new");
    setParams({}, { replace: true });
  }, [params, setParams]);
  const [dragId, setDragId] = useState<string | null>(null);
  const [overId, setOverId] = useState<string | null>(null);
  // Povleci in spusti: pravila dobijo prioritete 10, 20, 30 … po novem vrstnem redu.
  const reorder = async (fromId: string, toId: string) => {
    const list = rules.data ?? [];
    const from = list.findIndex((r) => r.id === fromId);
    const to = list.findIndex((r) => r.id === toId);
    if (from < 0 || to < 0 || from === to) return;
    const next = [...list];
    next.splice(to, 0, next.splice(from, 1)[0]);
    try {
      await Promise.all(
        next.map((rule, index) => ((index + 1) * 10 !== rule.priority && rule.canEdit ? api.updateRule(rule.id, toInput(rule, (index + 1) * 10)) : null)),
      );
      notify(t("rules.reordered"));
    } catch (error) {
      fail(error);
    }
    rules.reload();
  };
  const canCreate = organizations.some((o) => atLeast(o.role, "Admin"));

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("rules.title")}</h1>
          <Caption1 className="muted">
            {t("rules.intro")}
          </Caption1>
        </div>
        {canCreate && (
          <Button appearance="primary" icon={<AddRegular />} onClick={() => setEditing("new")}>
            {t("rules.new")}
          </Button>
        )}
      </div>

      {rules.loading && <Spinner />}
      {rules.error && (
        <MessageBar intent="error">
          <MessageBarBody>{rules.error}</MessageBarBody>
        </MessageBar>
      )}
      {rules.data?.length === 0 && <Body1 className="muted">{t("rules.empty")}</Body1>}

      {rules.data && rules.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th style={{ width: 110 }}>{t("rules.col.priority")}</th>
                <th>{t("rules.col.who")}</th>
                <th>{t("rules.col.signature")}</th>
                <th>{t("rules.col.organization")}</th>
                <th>{t("rules.col.state")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {rules.data.map((rule) => (
                <tr
                  key={rule.id}
                  draggable={rule.canEdit}
                  onDragStart={() => setDragId(rule.id)}
                  onDragOver={(e) => {
                    if (dragId) {
                      e.preventDefault();
                      setOverId(rule.id);
                    }
                  }}
                  onDragEnd={() => {
                    setDragId(null);
                    setOverId(null);
                  }}
                  onDrop={() => {
                    if (dragId) void reorder(dragId, rule.id);
                    setDragId(null);
                    setOverId(null);
                  }}
                  style={{ opacity: dragId === rule.id ? 0.5 : 1, boxShadow: overId === rule.id && dragId !== rule.id ? "inset 0 2px 0 var(--colorBrandStroke1, #b0263a)" : undefined }}
                >
                  <td style={{ whiteSpace: "nowrap" }}>
                    {rule.canEdit && <ReOrderDotsVerticalRegular style={{ cursor: "grab", verticalAlign: "middle", marginRight: 4 }} aria-label={t("rules.drag")} />}
                    {rule.priority}
                  </td>
                  <td>
                    {criteria(rule, t)}
                    {rule.description && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {rule.description}
                      </Caption1>
                    )}
                  </td>
                  <td>{rule.templateName}</td>
                  <td>{rule.organizationName}</td>
                  <td>
                    <Badge appearance="tint" color={stateColors[rule.state]}>
                      {t(`rules.state.${rule.state}`)}
                    </Badge>
                    {windowText(rule, t, formatDateTime) && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {windowText(rule, t, formatDateTime)}
                      </Caption1>
                    )}
                  </td>
                  <td style={{ textAlign: "right", whiteSpace: "nowrap" }}>
                    {rule.canEdit && (
                      <>
                        <Button size="small" appearance="subtle" icon={<EditRegular />} aria-label={t("rules.edit")} onClick={() => setEditing(rule)} />
                        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={t("rules.delete")} onClick={() => setDeleting(rule)} />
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
        preset={preset}
        onClose={() => {
          setEditing(null);
          setPreset(null);
        }}
        onSaved={() => {
          setEditing(null);
          rules.reload();
        }}
      />
      <ConfirmDialog
        open={deleting !== null}
        title={t("rules.deleteTitle")}
        danger
        confirmLabel={t("rules.delete")}
        onCancel={() => setDeleting(null)}
        onConfirm={() => {
          const rule = deleting!;
          setDeleting(null);
          api
            .deleteRule(rule.id)
            .then(() => {
              notify(t("rules.deleted"));
              rules.reload();
            })
            .catch(fail);
        }}
      >
        {deleting ? t("rules.deleteBody", { criteria: criteria(deleting, t) }) : ""}
      </ConfirmDialog>
    </div>
  );
}

function RuleDialog({ rule, preset, onClose, onSaved }: { rule: Rule | "new" | null; preset: { templateId: string; organizationId: string } | null; onClose: () => void; onSaved: () => void }) {
  const { api, organizations, fail, notify } = usePortal();
  const { t } = useI18n();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin"));
  const existing = rule !== "new" ? rule : null;
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;

  const [organizationId, setOrganizationId] = useState("");
  const [templates, setTemplates] = useState<TemplateSummary[]>([]);
  const [input, setInput] = useState<RuleInput>({ templateId: "", enabled: true });

  useEffect(() => {
    if (rule === null) return;
    setOrganizationId(existing?.organizationId ?? (preset?.organizationId || administered[0]?.id) ?? "");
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
            people: existing.people,
            groups: existing.groups,
            startsUtc: existing.startsUtc,
            endsUtc: existing.endsUtc,
          }
        : { templateId: preset?.templateId ?? "", enabled: true, priority: null },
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
      notify(t("rules.saved"));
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
          <DialogTitle>{existing ? t("rules.editTitle") : t("rules.new")}</DialogTitle>
          <DialogContent className="stack">
            <Field label={t("rules.field.organization")} hint={t("rules.field.organizationHint")}>
              <Select value={organizationId} disabled={!!existing} onChange={(_, d) => setOrganizationId(d.value)}>
                {administered.map((o) => (
                  <option key={o.id} value={o.id}>
                    {"  ".repeat(o.depth)}
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field label={t("rules.field.signature")} required>
              <Select value={input.templateId} onChange={(_, d) => set({ templateId: d.value })}>
                <option value="">{t("rules.choose")}</option>
                {templates.map((tpl) => (
                  <option key={tpl.id} value={tpl.id}>
                    {tpl.name}
                    {tpl.status !== "Live" ? t("rules.notPublished") : ""}
                  </option>
                ))}
              </Select>
            </Field>
            <AudienceFields value={input} onChange={set} />
            <details className="more">
              <summary>{t("common.moreOptions")}</summary>
              <div className="stack" style={{ marginTop: 12 }}>
            <div className="row">
              <Field label={t("rules.field.priority")} hint={t("rules.field.priorityHint")}>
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
              <Switch label={t("rules.enabled")} checked={input.enabled} onChange={(_, d) => set({ enabled: d.checked })} />
            </div>
            <Caption1 className="muted">
              <b>{t("rules.campaign.title")}</b>
              <br />
              {t("rules.campaign.intro")}
            </Caption1>
            <div className="row">
              <Field label={t("rules.field.startsUtc")} hint={t("rules.field.startsHint", { zone })} style={{ flex: 1 }}>
                <Input type="datetime-local" value={toLocalInput(input.startsUtc)} onChange={(_, d) => set({ startsUtc: fromLocalInput(d.value) })} />
              </Field>
              <Field label={t("rules.field.endsUtc")} hint={t("rules.field.endsHint", { zone })} style={{ flex: 1 }}>
                <Input type="datetime-local" value={toLocalInput(input.endsUtc)} onChange={(_, d) => set({ endsUtc: fromLocalInput(d.value) })} />
              </Field>
            </div>
            <Field label={t("rules.field.description")}>
              <Input value={input.description ?? ""} onChange={(_, d) => set({ description: d.value })} />
            </Field>
              </div>
            </details>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t("common.cancel")}</Button>
            <Button appearance="primary" disabled={!input.templateId || !organizationId} onClick={() => void save()}>
              {t("rules.save")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
