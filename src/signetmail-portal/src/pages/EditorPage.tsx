import {
  Body1,
  Button,
  Caption1,
  Field,
  Input,
  MessageBar,
  MessageBarBody,
  Menu,
  MenuDivider,
  MenuItem,
  MenuItemCheckbox,
  MenuList,
  MenuPopover,
  MenuTrigger,
  Spinner,
  Subtitle2,
  Switch,
  Tab,
  TabList,
  ToggleButton,
  Tooltip,
} from "@fluentui/react-components";
import {
  ArrowLeftRegular,
  AddSquareRegular,
  ArrowUndoRegular,
  MoreHorizontalRegular,
  CheckmarkCircleRegular,
  CopyRegular,
  DeleteRegular,
  DesktopRegular,
  EyeRegular,
  PhoneRegular,
  PauseCircleRegular,
  PersonKeyRegular,
  PlayCircleRegular,
  SaveRegular,
  SendRegular,
} from "@fluentui/react-icons";
import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { criteria } from "./RulesPage";
import { CommentDialog, ConfirmDialog, PersonPicker, SignatureFrame, StatusBadges } from "../components/common";
import { errorText, useLoad, usePortal } from "../lib/context";
import { useI18n, type MessageKey } from "../i18n";
import { atLeast } from "../lib/roles";
import { lintSignature } from "../lib/lint";
import { snippets } from "../lib/snippets";
import { joinStyle, splitStyle } from "../lib/templateParts";
import type { Preview, SignatureKind, Template, TemplateContent, TemplateSummary } from "../lib/types";
import { canEditVisually } from "../lib/visual";
import { celebrate } from "../lib/confetti";
import { defaultDesign, detachDesign, generateDesign, parseDesign, SAMPLE_PATHS, type DesignModel, type Layout } from "../lib/designer";
import { assignsOf, expressionOf, useExpressionValues } from "../lib/fieldValues";
import { SignatureDesigner } from "../components/SignatureDesigner";
import type { CodeEditorHandle } from "../components/CodeEditor";
import type { VisualEditorHandle } from "../components/VisualEditor";

// Urejevalnika sta težja (CodeMirror), zato se naložita šele, ko odpreš podpis.
const CodeEditor = lazy(() => import("../components/CodeEditor"));
const VisualEditor = lazy(() => import("../components/VisualEditor"));

type Mode = "designer" | "visual" | "html" | "css";
const MODE_KEY = "signetmail.editorMode";

function readMode(): Mode | null {
  try {
    const stored = window.localStorage.getItem(MODE_KEY);
    if (stored === "designer" || stored === "visual" || stored === "html" || stored === "css") return stored;
  } catch {
    // brskalnik brez shrambe
  }
  return null;
}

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
  { code: "{{ user.streetAddress }}", label: "editor.field.street" },
  { code: "{{ user.postalCode }} {{ user.city }}", label: "editor.field.city" },
  { code: "{{ user.country }}", label: "editor.field.country" },
  { code: "{{ user.fax }}", label: "editor.field.fax" },
  { code: "{{ user.ext.ext1 }}", label: "extensionAttribute1" },
  { code: "{{ org.name }}", label: "editor.field.orgName" },
  { code: "{{ org.address }}", label: "editor.field.orgAddress" },
  { code: "{{ org.website }}", label: "editor.field.orgWebsite" },
  { code: "{{ org.logoUrl }}", label: "Logo URL" },
  { code: "{{ org.accentColor }}", label: "editor.field.orgAccent" },
  { code: "{% if user.mobilePhone %}M {{ user.mobilePhone }}{% endif %}", label: "editor.field.conditional" },
  { code: "{% if user.my.linkedin %}<a href=\"{{ user.my.linkedin }}\">LinkedIn</a>{% endif %}", label: "editor.field.personal" },
  { code: '{% if user.vcardUrl %}<a href="{{ user.vcardUrl }}">vCard</a>{% endif %}', label: "editor.field.vcard" },
  {
    code: '{% if org.linkedinUrl %}<a href="{{ org.linkedinUrl }}">LinkedIn</a>{% endif %}{% if org.facebookUrl %} | <a href="{{ org.facebookUrl }}">Facebook</a>{% endif %}{% if org.instagramUrl %} | <a href="{{ org.instagramUrl }}">Instagram</a>{% endif %}',
    label: "editor.field.social",
  },
  {
    code: '{% if org.disclaimer %}<p style="font-size:10px;line-height:1.4;color:#8a94a3;margin:12px 0 0">{{ org.disclaimer | escape | newline_to_br }}</p>{% endif %}',
    label: "editor.field.disclaimer",
  },
];

function contentOf(template: Template): TemplateContent {
  return { newHtml: template.newHtml, newText: template.newText, replyHtml: template.replyHtml, replyText: template.replyText };
}

export function EditorPage() {
  const { templateId } = useParams();
  const { api, fail, notify, organizations, me, reloadOrganizations } = usePortal();
  const navigate = useNavigate();
  const { t, formatDateTime, lang } = useI18n();

  const loaded = useLoad(() => api.template(templateId!), [templateId]);
  const versions = useLoad(() => api.versions(templateId!), [templateId]);
  const rules = useLoad(() => api.rules(), []);

  const [summary, setSummary] = useState<TemplateSummary>();
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [content, setContent] = useState<TemplateContent>({ newHtml: "", newText: "", replyHtml: null, replyText: null });
  const [saved, setSaved] = useState<string>("");
  const [reply, setReply] = useState(false);
  const [textMode, setTextMode] = useState(false);
  const part: Part = `${reply ? "reply" : "new"}${textMode ? "Text" : "Html"}` as Part;
  const [busy, setBusy] = useState(false);
  const [dialog, setDialog] = useState<"publish" | "delete" | null>(null);

  // Predogled
  const [previewUpn, setPreviewUpn] = useState(me.upn);
  const previewKind: SignatureKind = reply ? "Reply" : "New";
  const [previewSource, setPreviewSource] = useState<"editor" | "live" | number>("editor");
  const [previewOrg, setPreviewOrg] = useState("");
  const [preview, setPreview] = useState<Preview>();
  const [previewError, setPreviewError] = useState<string | null>(null);

  const codeRef = useRef<CodeEditorHandle>(null);
  const visualRef = useRef<VisualEditorHandle>(null);
  const [mode, setModeState] = useState<Mode>(() => readMode() ?? "designer");
  const setMode = (next: Mode) => {
    setModeState(next);
    try {
      window.localStorage.setItem(MODE_KEY, next);
    } catch {
      // ni shrambe
    }
  };

  // Pogled predogleda
  const [device, setDevice] = useState<"desktop" | "mobile">("desktop");
  const [dark, setDark] = useState(false);
  const [inMail, setInMail] = useState(false);
  const [hideOptional, setHideOptional] = useState(false);

  useEffect(() => {
    if (!loaded.data) return;
    const tpl = loaded.data;
    setSummary(tpl.summary);
    setName(tpl.summary.name);
    setDescription(tpl.summary.description ?? "");
    setContent(contentOf(tpl));
    setSaved(JSON.stringify({ ...contentOf(tpl), name: tpl.summary.name, description: tpl.summary.description ?? "" }));
    setPreviewOrg(tpl.summary.organizationId);
    // Podpis iz oblikovalca se odpre v oblikovalcu.
    if (parseDesign(tpl.newHtml)) setModeState("designer");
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

  // Ctrl+S / Cmd+S shrani osnutek.
  const saveRef = useRef<() => void>(() => undefined);
  useEffect(() => {
    const handler = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") {
        e.preventDefault();
        saveRef.current();
      }
    };
    window.addEventListener("keydown", handler);
    return () => window.removeEventListener("keydown", handler);
  }, []);

  // Predogled v živo (z zamikom med tipkanjem).
  useEffect(() => {
    if (!summary) return;
    const handle = setTimeout(() => {
      api
        .preview(summary.id, {
          upn: previewUpn || null,
          kind: previewKind,
          organizationId: previewOrg || null,
          hideOptional,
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
  }, [api, summary, content, previewUpn, previewKind, previewSource, previewOrg, hideOptional]);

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

  saveRef.current = () => {
    if (dirty && !busy && canEdit) void save();
  };

  const isHtmlPart = !textMode;
  const split = useMemo(() => splitStyle(content[part] ?? ""), [content, part]);
  const visualOk = useMemo(() => canEditVisually(split.body).ok, [split.body]);
  const activeMode: Mode = !isHtmlPart ? "html" : mode === "visual" && !visualOk ? "html" : mode;

  // Oblikovalec
  const design = useMemo(() => parseDesign(content.newHtml), [content.newHtml]);
  const handEdited = useMemo(() => !!design && generateDesign(design).newHtml !== content.newHtml, [design, content.newHtml]);
  const orgFields = useMemo(
    () => organizations.find((o) => o.id === (previewOrg || summary?.organizationId))?.effectiveFields ?? {},
    [organizations, previewOrg, summary?.organizationId],
  );
  const [pendingLayout, setPendingLayout] = useState<Layout | "blank" | null>(null);
  const applyDesign = (model: DesignModel) => setContent(generateDesign(model));
  const applyLayout = (layout: Layout | "blank") => {
    if (layout !== "blank") return applyDesign(defaultDesign(orgFields, lang, layout));
    // Prazen podpis: brez omejitev oblikovalca, naprej v vizualnem urejevalniku.
    setContent({ newHtml: "", newText: "{{ user.displayName }}", replyHtml: null, replyText: null });
    setMode("visual");
  };
  const startDesign = (layout: Layout | "blank") => {
    if (content.newHtml.trim()) setPendingLayout(layout);
    else applyLayout(layout);
  };
  const sampleValues = useExpressionValues(api, summary?.id, SAMPLE_PATHS, { upn: previewUpn, organizationId: previewOrg }, activeMode === "designer");

  // Prave vrednosti polj v vizualnem urejevalniku
  const visualExpressions = useMemo(() => (split.body.match(/\{\{[\s\S]*?\}\}/g) ?? []).map(expressionOf), [split.body]);
  const visualValues = useExpressionValues(
    api,
    summary?.id,
    visualExpressions,
    { upn: previewUpn, organizationId: previewOrg, prelude: assignsOf(content[part] ?? "") },
    activeMode === "visual",
  );

  const setBody = (body: string) => setContent((c) => ({ ...c, [part]: joinStyle(splitStyle(c[part] ?? "").css, body) }));
  const setCss = (css: string) => setContent((c) => ({ ...c, [part]: joinStyle(css, splitStyle(c[part] ?? "").body) }));
  const setWhole = (value: string) => setContent((c) => ({ ...c, [part]: value }));

  const insert = (code: string) => {
    if (activeMode === "visual") visualRef.current?.insertHtml(code);
    else if (activeMode === "html") codeRef.current?.insert(code);
  };

  const lint = useMemo(() => (isHtmlPart ? lintSignature(content[part] ?? "") : []), [content, part, isHtmlPart]);

  const copyHtml = () => {
    if (!preview) return;
    void navigator.clipboard
      .writeText(preview.html)
      .then(() => notify(t("preview.copied")))
      .catch(fail);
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

  const openRules = rules.data?.filter((r) => r.templateId === summary.id) ?? [];
  const partLabel = t(parts.find((p) => p.key === part)!.label);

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
            {summary.reviewRequestedBy ? <Caption1 className="muted">{t("editor.reviewSentBy", { name: summary.reviewRequestedBy })}</Caption1> : null}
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
                disabled={busy || (!dirty && !summary.hasUnpublishedChanges)}
                onClick={() => setDialog("publish")}
              >
                {t("editor.publish")}
              </Button>
            </Tooltip>
          )}
          {canPublish && (
            <Menu>
              <MenuTrigger disableButtonEnhancement>
                <Button icon={<MoreHorizontalRegular />} aria-label={t("editor.more")} />
              </MenuTrigger>
              <MenuPopover>
                <MenuList>
                  {summary.status === "Live" && (
                    <MenuItem icon={<PauseCircleRegular />} disabled={busy} onClick={() => void run(() => api.disableTemplate(summary.id), t("editor.disabled"))}>
                      {t("editor.disable")}
                    </MenuItem>
                  )}
                  {summary.status === "Disabled" && (
                    <MenuItem icon={<PlayCircleRegular />} disabled={busy} onClick={() => void run(() => api.enableTemplate(summary.id), t("editor.enabled"))}>
                      {t("editor.enable")}
                    </MenuItem>
                  )}
                  <MenuItem icon={<PersonKeyRegular />} onClick={() => navigate(`/access?scopeType=Template&scopeId=${summary.id}`)}>
                    {t("editor.access")}
                  </MenuItem>
                  <MenuDivider />
                  <MenuItem icon={<DeleteRegular />} disabled={busy} onClick={() => setDialog("delete")}>
                    {t("editor.delete")}
                  </MenuItem>
                </MenuList>
              </MenuPopover>
            </Menu>
          )}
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
          <Field label={t("editor.name")}>
            <Input value={name} disabled={!canEdit} onChange={(_, d) => setName(d.value)} />
          </Field>

          <TabList selectedValue={reply ? "reply" : "new"} onTabSelect={(_, d) => setReply(d.value === "reply")}>
            <Tab value="new">{t("editor.tab.new")}</Tab>
            <Tab value="reply">{t("editor.tab.reply")}</Tab>
          </TabList>

          <div className="row" style={{ alignItems: "center", justifyContent: "space-between" }}>
            {canEdit && activeMode !== "css" && activeMode !== "designer" ? (
              <div className="row" style={{ gap: 6 }}>
                <Menu>
                  <MenuTrigger disableButtonEnhancement>
                    <Button size="small" icon={<AddSquareRegular />}>
                      {t("editor.insertFieldMenu")}
                    </Button>
                  </MenuTrigger>
                  <MenuPopover>
                    <MenuList>
                      {fields.map((f) => (
                        <MenuItem key={f.code} onClick={() => insert(f.code)}>
                          {f.label.startsWith("editor.") ? t(f.label as MessageKey) : f.label}
                        </MenuItem>
                      ))}
                    </MenuList>
                  </MenuPopover>
                </Menu>
                {isHtmlPart && (
                  <Menu>
                    <MenuTrigger disableButtonEnhancement>
                      <Button size="small" icon={<AddSquareRegular />}>
                        {t("editor.insertBlock")}
                      </Button>
                    </MenuTrigger>
                    <MenuPopover>
                      <MenuList>
                        {snippets.map((snippet) => (
                          <MenuItem key={snippet.id} onClick={() => insert(snippet.html)}>
                            {t(snippet.label)}
                          </MenuItem>
                        ))}
                      </MenuList>
                    </MenuPopover>
                  </Menu>
                )}
              </div>
            ) : (
              <span />
            )}
            {isHtmlPart && (
              <TabList selectedValue={activeMode} onTabSelect={(_, d) => setMode(d.value as Mode)} size="small" aria-label={t("editor.mode.label")}>
                <Tab value="designer">{t("designer.mode")}</Tab>
                <Tab value="visual">{t("editor.mode.visual")}</Tab>
                <Tab value="html">{t("editor.mode.html")}</Tab>
                <Tab value="css">{t("editor.mode.css")}</Tab>
              </TabList>
            )}
          </div>

          {isHtmlPart && mode === "visual" && !visualOk && (
            <MessageBar intent="info">
              <MessageBarBody>{t("editor.mode.visualBlocked")}</MessageBarBody>
            </MessageBar>
          )}

          <Suspense fallback={<Spinner label={t("editor.loading")} />}>
            {activeMode === "designer" && (
              <SignatureDesigner
                model={design}
                orgFields={orgFields}
                values={sampleValues}
                disabled={!canEdit}
                handEdited={handEdited}
                onChange={applyDesign}
                onStart={startDesign}
                onBlank={() => startDesign("blank")}
                onDetach={() => {
                  setContent((c) => ({ ...c, newHtml: detachDesign(c.newHtml) }));
                  setMode(visualOk ? "visual" : "html");
                }}
              />
            )}
            {activeMode === "visual" && (
              <VisualEditor
                ref={visualRef}
                key={part}
                body={split.body}
                css={split.css}
                disabled={!canEdit}
                label={partLabel}
                onChange={setBody}
                values={visualValues}
              />
            )}
            {activeMode === "html" && (
              <CodeEditor
                ref={codeRef}
                key={`${part}-html`}
                language={isHtmlPart ? "html" : "text"}
                label={partLabel}
                value={isHtmlPart ? split.body : (content[part] ?? "")}
                readOnly={!canEdit}
                placeholderText={reply ? t("editor.replyPlaceholder") : undefined}
                onChange={isHtmlPart ? setBody : setWhole}
              />
            )}
            {activeMode === "css" && (
              <>
                <CodeEditor
                  key={`${part}-css`}
                  language="css"
                  label={`${partLabel} · CSS`}
                  value={split.css}
                  readOnly={!canEdit}
                  placeholderText={t("editor.cssPlaceholder")}
                  onChange={setCss}
                />
                <Caption1 className="muted">{t("editor.css.hint")}</Caption1>
              </>
            )}
          </Suspense>
          {activeMode === "html" && isHtmlPart && <Caption1 className="muted">{t("editor.outlookHint")}</Caption1>}

          {isHtmlPart && lint.length > 0 && (
            <MessageBar intent={lint.some((i) => i.level === "warning") ? "warning" : "info"}>
              <MessageBarBody>
                <b>{t("lint.title")}</b>
                <ul className="lint-list">
                  {lint.map((issue) => (
                    <li key={issue.code}>{t(`lint.${issue.code}`, { count: issue.count ?? 0 })}</li>
                  ))}
                </ul>
              </MessageBarBody>
            </MessageBar>
          )}

          <details className="more">
            <summary>{t("editor.advanced")}</summary>
            <div className="stack" style={{ marginTop: 12 }}>
              <Field label={t("editor.description")}>
                <Input value={description} disabled={!canEdit} onChange={(_, d) => setDescription(d.value)} />
              </Field>
              <Switch label={t("editor.textMode")} checked={textMode} onChange={(_, d) => setTextMode(d.checked)} />
              {preview && (
                <>
                  <div>
                    <Caption1 className="muted">{t("preview.html")}</Caption1>
                    <div style={{ margin: "6px 0" }}>
                      <Button size="small" icon={<CopyRegular />} onClick={copyHtml}>
                        {t("preview.copy")}
                      </Button>
                    </div>
                    <pre className="code panel panel-pad" style={{ whiteSpace: "pre-wrap", margin: 0, wordBreak: "break-all" }}>
                      {preview.html}
                    </pre>
                  </div>
                  <div>
                    <Caption1 className="muted">{t("editor.textVersion", { hash: preview.hash })}</Caption1>
                    <pre className="code panel panel-pad" style={{ whiteSpace: "pre-wrap", margin: "6px 0 0" }}>
                      {preview.text}
                    </pre>
                  </div>
                </>
              )}
            </div>
          </details>
        </div>

        <div className="stack">
          <div className="row" style={{ alignItems: "flex-end" }}>
            <div style={{ flex: 1, minWidth: 200 }}>
              <PersonPicker label={t("editor.previewFor")} value={previewUpn} onChange={(upn) => setPreviewUpn(upn)} />
            </div>
            <ToggleButton icon={<DesktopRegular />} checked={device === "desktop"} onClick={() => setDevice("desktop")} aria-label={t("preview.device.desktop")} />
            <ToggleButton icon={<PhoneRegular />} checked={device === "mobile"} onClick={() => setDevice("mobile")} aria-label={t("preview.device.mobile")} />
            <Menu
              checkedValues={{ view: [...(dark ? ["dark"] : []), ...(inMail ? ["mail"] : []), ...(hideOptional ? ["optional"] : [])] }}
              onCheckedValueChange={(_, d) => {
                const on = d.checkedItems;
                setDark(on.includes("dark"));
                setInMail(on.includes("mail"));
                setHideOptional(on.includes("optional"));
              }}
            >
              <MenuTrigger disableButtonEnhancement>
                <Button icon={<MoreHorizontalRegular />} aria-label={t("preview.options")} />
              </MenuTrigger>
              <MenuPopover>
                <MenuList>
                  <MenuItemCheckbox name="view" value="dark">
                    {t("preview.dark")}
                  </MenuItemCheckbox>
                  <MenuItemCheckbox name="view" value="mail">
                    {t("preview.inMail")}
                  </MenuItemCheckbox>
                  <MenuItemCheckbox name="view" value="optional">
                    {t("preview.hideOptional")}
                  </MenuItemCheckbox>
                </MenuList>
              </MenuPopover>
            </Menu>
          </div>

          {previewError ? (
            <MessageBar intent="error">
              <MessageBarBody>{previewError}</MessageBarBody>
            </MessageBar>
          ) : null}
          <div className="preview-box">
            {preview && (
              <SignatureFrame html={preview.html} minHeight={180} title={t("editor.previewTitle")} width={device === "mobile" ? 360 : undefined} dark={dark} mail={inMail} />
            )}
          </div>
          {previewSource !== "editor" && (
            <MessageBar intent="info">
              <MessageBarBody>
                {previewSource === "live" ? t("editor.source.live", { version: summary.publishedVersion ?? 0 }) : t("editor.source.version", { version: previewSource })}{" "}
                <Button size="small" appearance="transparent" onClick={() => setPreviewSource("editor")}>
                  {t("editor.source.editing")}
                </Button>
              </MessageBarBody>
            </MessageBar>
          )}

          <div className="panel panel-pad stack">
            <Subtitle2>{t("editor.assign.title")}</Subtitle2>
            {openRules.length === 0 && <Body1 className="muted">{t("editor.assign.none")}</Body1>}
            {openRules.map((r) => (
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

          <details className="more">
            <summary>
              {t("editor.history")} ({versions.data?.length ?? 0})
            </summary>
            <div className="stack" style={{ marginTop: 12 }}>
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
          </details>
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
          void run(async () => {
            if (dirty) {
              await api.saveTemplate(summary.id, { ...content, name, description: description || null });
              setSaved(JSON.stringify({ ...content, name, description }));
            }
            const result = await api.publishTemplate(summary.id, comment);
            celebrate();
            return result;
          }, t("editor.published"));
        }}
      />
      <ConfirmDialog
        open={pendingLayout !== null}
        title={t("designer.start.replaceTitle")}
        confirmLabel={t("designer.start.replace")}
        onCancel={() => setPendingLayout(null)}
        onConfirm={() => {
          if (pendingLayout) applyLayout(pendingLayout);
          setPendingLayout(null);
        }}
      >
        {t("designer.start.replaceBody")}
      </ConfirmDialog>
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
