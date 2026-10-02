import {
  Body1,
  Button,
  Caption1,
  Field,
  Input,
  MessageBar,
  MessageBarBody,
  Select,
  Spinner,
  Subtitle2,
  Tab,
  TabList,
  Textarea,
  ToggleButton,
  Tooltip,
} from "@fluentui/react-components";
import {
  ArrowLeftRegular,
  ArrowUndoRegular,
  CheckmarkCircleRegular,
  DeleteRegular,
  EyeRegular,
  PauseCircleRegular,
  PersonKeyRegular,
  PlayCircleRegular,
  SaveRegular,
  SendRegular,
} from "@fluentui/react-icons";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { criteria } from "./RulesPage";
import { CommentDialog, ConfirmDialog, PersonPicker, SignatureFrame, StatusBadges } from "../components/common";
import { errorText, useLoad, usePortal } from "../lib/context";
import { useI18n, type MessageKey } from "../i18n";
import { atLeast, roleLabelKeys } from "../lib/roles";
import type { Preview, SignatureKind, Template, TemplateContent, TemplateSummary } from "../lib/types";

type Part = keyof TemplateContent;

const parts: { key: Part; label: MessageKey }[] = [
  { key: "newHtml", label: "editor.part.newHtml" },
  { key: "newText", label: "editor.part.newText" },
  { key: "replyHtml", label: "editor.part.replyHtml" },
  { key: "replyText", label: "editor.part.replyText" },
];

/** Polja, ki jih predloga lahko uporabi — klik vstavi na mesto kazalca. */
const fields: { code: string; label: MessageKey | string }[] = [
  { code: "{{ user.displayName }}", label: "editor.field.displayName" },
  { code: "{{ user.jobTitle }}", label: "editor.field.jobTitle" },
  { code: "{{ user.department }}", label: "editor.field.department" },
  { code: "{{ user.companyName }}", label: "editor.field.company" },
  { code: "{{ user.businessPhone }}", label: "editor.field.businessPhone" },
  { code: "{{ user.mobilePhone }}", label: "editor.field.mobilePhone" },
  { code: "{{ user.mail }}", label: "editor.field.mail" },
  { code: "{{ user.officeLocation }}", label: "editor.field.office" },
  { code: "{{ user.ext.ext1 }}", label: "extensionAttribute1" },
  { code: "{{ org.name }}", label: "editor.field.orgName" },
  { code: "{{ org.address }}", label: "editor.field.orgAddress" },
  { code: "{{ org.website }}", label: "editor.field.orgWebsite" },
  { code: "{{ org.logoUrl }}", label: "Logo URL" },
  { code: "{{ org.accentColor }}", label: "editor.field.orgAccent" },
  { code: "{% if user.mobilePhone %}M {{ user.mobilePhone }}{% endif %}", label: "editor.field.conditional" },
];

function contentOf(template: Template): TemplateContent {
  return { newHtml: template.newHtml, newText: template.newText, replyHtml: template.replyHtml, replyText: template.replyText };
}

export function EditorPage() {
  const { templateId } = useParams();
  const { api, fail, notify, organizations, me, reloadOrganizations } = usePortal();
  const navigate = useNavigate();
  const { t, formatDateTime } = useI18n();

  const loaded = useLoad(() => api.template(templateId!), [templateId]);
  const versions = useLoad(() => api.versions(templateId!), [templateId]);
  const rules = useLoad(() => api.rules(), []);

  const [summary, setSummary] = useState<TemplateSummary>();
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [content, setContent] = useState<TemplateContent>({ newHtml: "", newText: "", replyHtml: null, replyText: null });
  const [saved, setSaved] = useState<string>("");
  const [part, setPart] = useState<Part>("newHtml");
  const [busy, setBusy] = useState(false);
  const [dialog, setDialog] = useState<"publish" | "delete" | null>(null);

  // Predogled
  const [previewUpn, setPreviewUpn] = useState(me.upn);
  const [previewKind, setPreviewKind] = useState<SignatureKind>("New");
  const [previewSource, setPreviewSource] = useState<"editor" | "live" | number>("editor");
  const [previewOrg, setPreviewOrg] = useState("");
  const [preview, setPreview] = useState<Preview>();
  const [previewError, setPreviewError] = useState<string | null>(null);

  const textareaRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    if (!loaded.data) return;
    const tpl = loaded.data;
    setSummary(tpl.summary);
    setName(tpl.summary.name);
    setDescription(tpl.summary.description ?? "");
    setContent(contentOf(tpl));
    setSaved(JSON.stringify({ ...contentOf(tpl), name: tpl.summary.name, description: tpl.summary.description ?? "" }));
    setPreviewOrg(tpl.summary.organizationId);
  }, [loaded.data]);

  const dirty = useMemo(
    () => saved !== "" && saved !== JSON.stringify({ ...content, name, description }),
    [saved, content, name, description],
  );

  // Opozorilo pred zapuščanjem strani z neshranjenimi spremembami.
  useEffect(() => {
    if (!dirty) return;
    const handler = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  // Predogled v živo (z zamikom med tipkanjem).
  useEffect(() => {
    if (!summary) return;
    const handle = setTimeout(() => {
      api
        .preview(summary.id, {
          upn: previewUpn || null,
          kind: previewKind,
          organizationId: previewOrg || null,
          ...(previewSource === "editor"
            ? { content }
            : previewSource === "live"
              ? { source: "live" as const }
              : { version: previewSource }),
        })
        .then((p) => {
          setPreview(p);
          setPreviewError(null);
        })
        .catch((e: unknown) => setPreviewError(errorText(e)));
    }, 350);
    return () => clearTimeout(handle);
  }, [api, summary, content, previewUpn, previewKind, previewSource, previewOrg]);

  const role = summary?.role ?? "None";
  const canEdit = atLeast(role, "Editor");
  const canPublish = atLeast(role, "Admin");

  const run = useCallback(
    async (action: () => Promise<TemplateSummary | void>, message: string) => {
      setBusy(true);
      try {
        const result = await action();
        if (result) setSummary(result);
        notify(message);
        versions.reload();
      } catch (error) {
        fail(error);
      } finally {
        setBusy(false);
      }
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [notify, fail],
  );

  const save = async () => {
    if (!summary) return;
    await run(async () => {
      const result = await api.saveTemplate(summary.id, { ...content, name, description: description || null });
      setSaved(JSON.stringify({ ...content, name, description }));
      return result;
    }, t("editor.saved"));
  };

  const insert = (code: string) => {
    const el = textareaRef.current;
    const current = content[part] ?? "";
    const start = el?.selectionStart ?? current.length;
    const end = el?.selectionEnd ?? current.length;
    const next = current.slice(0, start) + code + current.slice(end);
    setContent({ ...content, [part]: next });
    requestAnimationFrame(() => {
      el?.focus();
      el?.setSelectionRange(start + code.length, start + code.length);
    });
  };

  if (loaded.loading && !summary) return <div className="page"><Spinner label={t("editor.loading")} /></div>;
  if (loaded.error) {
    return (
      <div className="page">
        <MessageBar intent="error">
          <MessageBarBody>{loaded.error}</MessageBarBody>
        </MessageBar>
      </div>
    );
  }
  if (!summary) return null;

  const organization = organizations.find((o) => o.id === summary.organizationId);

  return (
    <div className="page">
      <div className="page-header">
        <div className="stack" style={{ gap: 6 }}>
          <Link to={`/organizations/${summary.organizationId}`} className="muted" style={{ display: "inline-flex", gap: 6, alignItems: "center" }}>
            <ArrowLeftRegular /> {organization?.name ?? t("editor.backFallback")}
          </Link>
          <h1>{summary.name}</h1>
          <div className="row" style={{ gap: 8, alignItems: "center" }}>
            <StatusBadges template={summary} />
            <Caption1 className="muted">
              {t("editor.roleLine", { slug: summary.slug, role: t(roleLabelKeys[role]) })}
              {summary.reviewRequestedBy ? t("editor.reviewSentBy", { name: summary.reviewRequestedBy }) : ""}
            </Caption1>
          </div>
        </div>
        <div className="toolbar">
          {canEdit && (
            <Button appearance={dirty ? "primary" : "secondary"} icon={<SaveRegular />} disabled={!dirty || busy} onClick={() => void save()}>
              {t("editor.saveDraft")}
            </Button>
          )}
          {canEdit && !canPublish && (
            <Tooltip content={t("editor.submitTooltip")} relationship="description">
              <Button
                icon={<SendRegular />}
                disabled={dirty || busy || !summary.hasUnpublishedChanges || summary.reviewRequested}
                onClick={() => void run(() => api.submitTemplate(summary.id), t("editor.submitted"))}
              >
                {t("editor.submit")}
              </Button>
            </Tooltip>
          )}
          {canPublish && (
            <Tooltip content={dirty ? t("editor.publishTooltipDirty") : t("editor.publishTooltip")} relationship="description">
              <Button
                appearance={!dirty && summary.hasUnpublishedChanges ? "primary" : "secondary"}
                icon={<CheckmarkCircleRegular />}
                disabled={dirty || busy || !summary.hasUnpublishedChanges}
                onClick={() => setDialog("publish")}
              >
                {t("editor.publish")}
              </Button>
            </Tooltip>
          )}
          {canPublish && summary.status === "Live" && (
            <Button icon={<PauseCircleRegular />} disabled={busy} onClick={() => void run(() => api.disableTemplate(summary.id), t("editor.disabled"))}>
              {t("editor.disable")}
            </Button>
          )}
          {canPublish && summary.status === "Disabled" && (
            <Button icon={<PlayCircleRegular />} disabled={busy} onClick={() => void run(() => api.enableTemplate(summary.id), t("editor.enabled"))}>
              {t("editor.enable")}
            </Button>
          )}
          {canPublish && (
            <Button icon={<PersonKeyRegular />} onClick={() => navigate(`/access?scopeType=Template&scopeId=${summary.id}`)}>
              {t("editor.access")}
            </Button>
          )}
          {canPublish && <Button icon={<DeleteRegular />} disabled={busy} onClick={() => setDialog("delete")} aria-label={t("editor.delete")} />}
        </div>
      </div>

      {summary.reviewRequested && canPublish && (
        <MessageBar intent="warning" style={{ marginBottom: 16 }}>
          <MessageBarBody>
            <b>{summary.reviewRequestedBy}</b> {t("editor.reviewBanner")}
          </MessageBarBody>
        </MessageBar>
      )}

      <div className="editor">
        <div className="stack">
          <div className="row">
            <Field label={t("editor.name")} style={{ flex: 1, minWidth: 200 }}>
              <Input value={name} disabled={!canEdit} onChange={(_, d) => setName(d.value)} />
            </Field>
            <Field label={t("editor.description")} style={{ flex: 2, minWidth: 200 }}>
              <Input value={description} disabled={!canEdit} onChange={(_, d) => setDescription(d.value)} />
            </Field>
          </div>

          <TabList selectedValue={part} onTabSelect={(_, d) => setPart(d.value as Part)} size="small">
            {parts.map((p) => (
              <Tab key={p.key} value={p.key}>
                {t(p.label)}
              </Tab>
            ))}
          </TabList>

          <Textarea
            ref={textareaRef}
            className="code"
            value={content[part] ?? ""}
            disabled={!canEdit}
            resize="vertical"
            spellCheck={false}
            placeholder={part.startsWith("reply") ? t("editor.replyPlaceholder") : ""}
            onChange={(_, d) => setContent({ ...content, [part]: d.value })}
            aria-label={t(parts.find((p) => p.key === part)!.label)}
          />

          {canEdit && (
            <div className="stack" style={{ gap: 6 }}>
              <Caption1 className="muted">{t("editor.insertField")}</Caption1>
              <div className="field-chips">
                {fields.map((f) => (
                  <Button key={f.code} size="small" appearance="outline" onClick={() => insert(f.code)} title={f.code}>
                    {f.label.startsWith("editor.") ? t(f.label as MessageKey) : f.label}
                  </Button>
                ))}
              </div>
              <Caption1 className="muted">
                {t("editor.outlookHint")}
              </Caption1>
            </div>
          )}
        </div>

        <div className="stack">
          <div className="row">
            <div style={{ flex: 2, minWidth: 220 }}>
              <PersonPicker label={t("editor.previewFor")} value={previewUpn} onChange={(upn) => setPreviewUpn(upn)} />
            </div>
            <Field label={t("editor.organization")} style={{ flex: 1, minWidth: 160 }}>
              <Select value={previewOrg} onChange={(_, d) => setPreviewOrg(d.value)}>
                {organizations.map((o) => (
                  <option key={o.id} value={o.id}>
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
          </div>
          <div className="row" style={{ alignItems: "center" }}>
            <ToggleButton size="small" checked={previewKind === "New"} onClick={() => setPreviewKind("New")}>
              {t("editor.kindNew")}
            </ToggleButton>
            <ToggleButton size="small" checked={previewKind === "Reply"} onClick={() => setPreviewKind("Reply")}>
              {t("editor.kindReply")}
            </ToggleButton>
            <Select
              size="small"
              value={String(previewSource)}
              onChange={(_, d) => setPreviewSource(d.value === "editor" || d.value === "live" ? d.value : Number(d.value))}
              aria-label={t("editor.sourceLabel")}
            >
              <option value="editor">{dirty ? t("editor.source.editingUnsaved") : t("editor.source.editing")}</option>
              {summary.publishedVersion && <option value="live">{t("editor.source.live", { version: summary.publishedVersion })}</option>}
              {versions.data
                ?.filter((v) => v.version !== summary.publishedVersion)
                .map((v) => (
                  <option key={v.version} value={v.version}>
                    {t("editor.source.version", { version: v.version })}
                  </option>
                ))}
            </Select>
          </div>

          {previewError ? (
            <MessageBar intent="error">
              <MessageBarBody>{previewError}</MessageBarBody>
            </MessageBar>
          ) : null}
          <div className="preview-box">{preview && <SignatureFrame html={preview.html} minHeight={180} title={t("editor.previewTitle")} />}</div>
          {preview && (
            <details>
              <summary className="muted" style={{ cursor: "pointer" }}>
                {t("editor.textVersion", { hash: preview.hash })}
              </summary>
              <pre className="code panel panel-pad" style={{ whiteSpace: "pre-wrap", margin: "8px 0 0" }}>
                {preview.text}
              </pre>
            </details>
          )}

          <div className="panel panel-pad stack">
            <Subtitle2>{t("editor.assign.title")}</Subtitle2>
            {rules.data && rules.data.filter((r) => r.templateId === summary.id).length === 0 && (
              <Body1 className="muted">{t("editor.assign.none")}</Body1>
            )}
            {rules.data
              ?.filter((r) => r.templateId === summary.id)
              .map((r) => (
                <div key={r.id} className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
                  <Body1>{criteria(r, t)}</Body1>
                  <Caption1 className="muted">{t(`rules.state.${r.state}`)}</Caption1>
                </div>
              ))}
            {canPublish && (
              <div className="toolbar">
                <Button size="small" icon={<PersonKeyRegular />} onClick={() => navigate(`/rules?template=${summary.id}&org=${summary.organizationId}`)}>
                  {t("editor.assign.add")}
                </Button>
                <Button size="small" appearance="subtle" onClick={() => navigate("/rules")}>
                  {t("editor.assign.manage")}
                </Button>
              </div>
            )}
          </div>

          <div className="panel panel-pad stack">
            <Subtitle2>{t("editor.history")}</Subtitle2>
            {versions.data?.length === 0 && <Body1 className="muted">{t("editor.historyEmpty")}</Body1>}
            {versions.data?.map((v) => (
              <div key={v.version} className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
                <div>
                  <Body1>
                    <b>v{v.version}</b>
                    {v.isLive ? t("editor.liveSuffix") : ""} · {formatDateTime(v.publishedUtc)} · {v.publishedBy}
                  </Body1>
                  {v.comment && <Caption1 className="muted" style={{ display: "block" }}>{v.comment}</Caption1>}
                </div>
                <div className="toolbar">
                  <Button size="small" icon={<EyeRegular />} onClick={() => setPreviewSource(v.isLive ? "live" : v.version)}>
                    {t("editor.preview")}
                  </Button>
                  {canEdit && (
                    <Button
                      size="small"
                      icon={<ArrowUndoRegular />}
                      disabled={busy}
                      onClick={() =>
                        void run(async () => {
                          const result = await api.restoreVersion(summary.id, v.version);
                          loaded.reload();
                          return result;
                        }, t("editor.restored", { version: v.version }))
                      }
                    >
                      {t("editor.restore")}
                    </Button>
                  )}
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>

      <CommentDialog
        open={dialog === "publish"}
        title={t("editor.publishTitle", { name: summary.name })}
        label={t("editor.publishComment")}
        confirmLabel={t("editor.publish")}
        onCancel={() => setDialog(null)}
        onConfirm={(comment) => {
          setDialog(null);
          void run(() => api.publishTemplate(summary.id, comment), t("editor.published"));
        }}
      />
      <ConfirmDialog
        open={dialog === "delete"}
        title={t("editor.deleteTitle")}
        danger
        confirmLabel={t("editor.delete")}
        onCancel={() => setDialog(null)}
        onConfirm={() => {
          setDialog(null);
          void api
            .deleteTemplate(summary.id)
            .then(async () => {
              notify(t("editor.deleted"));
              await reloadOrganizations();
              navigate(`/organizations/${summary.organizationId}`);
            })
            .catch(fail);
        }}
      >
        {t("editor.deleteBodyPre")} <b>{summary.name}</b> {t("editor.deleteBodyPost")}
      </ConfirmDialog>
    </div>
  );
}
