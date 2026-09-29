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
import { CommentDialog, ConfirmDialog, PersonPicker, SignatureFrame, StatusBadges } from "../components/common";
import { errorText, useLoad, usePortal } from "../lib/context";
import { atLeast, formatDate, roleLabels } from "../lib/roles";
import type { Preview, SignatureKind, Template, TemplateContent, TemplateSummary } from "../lib/types";

type Part = keyof TemplateContent;

const parts: { key: Part; label: string }[] = [
  { key: "newHtml", label: "Nov mail · HTML" },
  { key: "newText", label: "Nov mail · besedilo" },
  { key: "replyHtml", label: "Odgovor · HTML" },
  { key: "replyText", label: "Odgovor · besedilo" },
];

/** Polja, ki jih predloga lahko uporabi — klik vstavi na mesto kazalca. */
const fields: { code: string; label: string }[] = [
  { code: "{{ user.displayName }}", label: "Ime in priimek" },
  { code: "{{ user.jobTitle }}", label: "Funkcija" },
  { code: "{{ user.department }}", label: "Oddelek" },
  { code: "{{ user.companyName }}", label: "Podjetje (AD)" },
  { code: "{{ user.businessPhone }}", label: "Telefon" },
  { code: "{{ user.mobilePhone }}", label: "Mobitel" },
  { code: "{{ user.mail }}", label: "E-pošta" },
  { code: "{{ user.officeLocation }}", label: "Pisarna" },
  { code: "{{ user.ext.ext1 }}", label: "extensionAttribute1" },
  { code: "{{ org.name }}", label: "Ime organizacije" },
  { code: "{{ org.address }}", label: "Naslov" },
  { code: "{{ org.website }}", label: "Splet" },
  { code: "{{ org.logoUrl }}", label: "Logo URL" },
  { code: "{{ org.accentColor }}", label: "Barva" },
  { code: "{% if user.mobilePhone %}M {{ user.mobilePhone }}{% endif %}", label: "Pogoj: samo če obstaja" },
];

function contentOf(template: Template): TemplateContent {
  return { newHtml: template.newHtml, newText: template.newText, replyHtml: template.replyHtml, replyText: template.replyText };
}

export function EditorPage() {
  const { templateId } = useParams();
  const { api, fail, notify, organizations, me, reloadOrganizations } = usePortal();
  const navigate = useNavigate();

  const loaded = useLoad(() => api.template(templateId!), [templateId]);
  const versions = useLoad(() => api.versions(templateId!), [templateId]);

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
    const t = loaded.data;
    setSummary(t.summary);
    setName(t.summary.name);
    setDescription(t.summary.description ?? "");
    setContent(contentOf(t));
    setSaved(JSON.stringify({ ...contentOf(t), name: t.summary.name, description: t.summary.description ?? "" }));
    setPreviewOrg(t.summary.organizationId);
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
    }, "Osnutek shranjen");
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

  if (loaded.loading && !summary) return <div className="page"><Spinner label="Nalagam podpis …" /></div>;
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
            <ArrowLeftRegular /> {organization?.name ?? "Podpisi"}
          </Link>
          <h1>{summary.name}</h1>
          <div className="row" style={{ gap: 8, alignItems: "center" }}>
            <StatusBadges template={summary} />
            <Caption1 className="muted">
              {summary.slug} · vaša vloga: {roleLabels[role]}
              {summary.reviewRequestedBy ? ` · v pregled poslal ${summary.reviewRequestedBy}` : ""}
            </Caption1>
          </div>
        </div>
        <div className="toolbar">
          {canEdit && (
            <Button appearance={dirty ? "primary" : "secondary"} icon={<SaveRegular />} disabled={!dirty || busy} onClick={() => void save()}>
              Shrani osnutek
            </Button>
          )}
          {canEdit && !canPublish && (
            <Tooltip content="Admin bo osnutek pregledal in objavil." relationship="description">
              <Button
                icon={<SendRegular />}
                disabled={dirty || busy || !summary.hasUnpublishedChanges || summary.reviewRequested}
                onClick={() => void run(() => api.submitTemplate(summary.id), "Poslano v pregled")}
              >
                Pošlji v pregled
              </Button>
            </Tooltip>
          )}
          {canPublish && (
            <Tooltip content={dirty ? "Najprej shranite osnutek." : "Uporabniki dobijo to verzijo ob naslednjem mailu."} relationship="description">
              <Button
                appearance={!dirty && summary.hasUnpublishedChanges ? "primary" : "secondary"}
                icon={<CheckmarkCircleRegular />}
                disabled={dirty || busy || !summary.hasUnpublishedChanges}
                onClick={() => setDialog("publish")}
              >
                Objavi
              </Button>
            </Tooltip>
          )}
          {canPublish && summary.status === "Live" && (
            <Button icon={<PauseCircleRegular />} disabled={busy} onClick={() => void run(() => api.disableTemplate(summary.id), "Podpis izklopljen")}>
              Izklopi
            </Button>
          )}
          {canPublish && summary.status === "Disabled" && (
            <Button icon={<PlayCircleRegular />} disabled={busy} onClick={() => void run(() => api.enableTemplate(summary.id), "Podpis vklopljen")}>
              Vklopi
            </Button>
          )}
          {canPublish && (
            <Button icon={<PersonKeyRegular />} onClick={() => navigate(`/access?scopeType=Template&scopeId=${summary.id}`)}>
              Dostopi
            </Button>
          )}
          {canPublish && <Button icon={<DeleteRegular />} disabled={busy} onClick={() => setDialog("delete")} aria-label="Izbriši" />}
        </div>
      </div>

      {summary.reviewRequested && canPublish && (
        <MessageBar intent="warning" style={{ marginBottom: 16 }}>
          <MessageBarBody>
            <b>{summary.reviewRequestedBy}</b> je poslal osnutek v pregled. Preverite predogled (vir "Trenutno urejanje") in objavite.
          </MessageBarBody>
        </MessageBar>
      )}

      <div className="editor">
        <div className="stack">
          <div className="row">
            <Field label="Ime" style={{ flex: 1, minWidth: 200 }}>
              <Input value={name} disabled={!canEdit} onChange={(_, d) => setName(d.value)} />
            </Field>
            <Field label="Opis" style={{ flex: 2, minWidth: 200 }}>
              <Input value={description} disabled={!canEdit} onChange={(_, d) => setDescription(d.value)} />
            </Field>
          </div>

          <TabList selectedValue={part} onTabSelect={(_, d) => setPart(d.value as Part)} size="small">
            {parts.map((p) => (
              <Tab key={p.key} value={p.key}>
                {p.label}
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
            placeholder={part.startsWith("reply") ? "Prazno = enako kot za nov mail" : ""}
            onChange={(_, d) => setContent({ ...content, [part]: d.value })}
            aria-label={parts.find((p) => p.key === part)?.label}
          />

          {canEdit && (
            <div className="stack" style={{ gap: 6 }}>
              <Caption1 className="muted">Vstavi polje (vrednosti iz Entra ID / AD in organizacije):</Caption1>
              <div className="field-chips">
                {fields.map((f) => (
                  <Button key={f.code} size="small" appearance="outline" onClick={() => insert(f.code)} title={f.code}>
                    {f.label}
                  </Button>
                ))}
              </div>
              <Caption1 className="muted">
                Za Outlook: postavitev s tabelami, ves slog inline, slike z absolutnim https:// naslovom ter width/height.
              </Caption1>
            </div>
          )}
        </div>

        <div className="stack">
          <div className="row">
            <div style={{ flex: 2, minWidth: 220 }}>
              <PersonPicker label="Predogled za" value={previewUpn} onChange={(upn) => setPreviewUpn(upn)} />
            </div>
            <Field label="Organizacija" style={{ flex: 1, minWidth: 160 }}>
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
              Nov mail
            </ToggleButton>
            <ToggleButton size="small" checked={previewKind === "Reply"} onClick={() => setPreviewKind("Reply")}>
              Odgovor
            </ToggleButton>
            <Select
              size="small"
              value={String(previewSource)}
              onChange={(_, d) => setPreviewSource(d.value === "editor" || d.value === "live" ? d.value : Number(d.value))}
              aria-label="Vir predogleda"
            >
              <option value="editor">Trenutno urejanje{dirty ? " (neshranjeno)" : ""}</option>
              {summary.publishedVersion && <option value="live">Objavljena verzija v{summary.publishedVersion}</option>}
              {versions.data
                ?.filter((v) => v.version !== summary.publishedVersion)
                .map((v) => (
                  <option key={v.version} value={v.version}>
                    Verzija {v.version}
                  </option>
                ))}
            </Select>
          </div>

          {previewError ? (
            <MessageBar intent="error">
              <MessageBarBody>{previewError}</MessageBarBody>
            </MessageBar>
          ) : null}
          <div className="preview-box">{preview && <SignatureFrame html={preview.html} minHeight={180} title="Predogled podpisa" />}</div>
          {preview && (
            <details>
              <summary className="muted" style={{ cursor: "pointer" }}>
                Besedilna verzija · hash {preview.hash}
              </summary>
              <pre className="code panel panel-pad" style={{ whiteSpace: "pre-wrap", margin: "8px 0 0" }}>
                {preview.text}
              </pre>
            </details>
          )}

          <div className="panel panel-pad stack">
            <Subtitle2>Zgodovina objav</Subtitle2>
            {versions.data?.length === 0 && <Body1 className="muted">Podpis še ni bil objavljen.</Body1>}
            {versions.data?.map((v) => (
              <div key={v.version} className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
                <div>
                  <Body1>
                    <b>v{v.version}</b>
                    {v.isLive ? " · objavljena" : ""} · {formatDate(v.publishedUtc)} · {v.publishedBy}
                  </Body1>
                  {v.comment && <Caption1 className="muted" style={{ display: "block" }}>{v.comment}</Caption1>}
                </div>
                <div className="toolbar">
                  <Button size="small" icon={<EyeRegular />} onClick={() => setPreviewSource(v.isLive ? "live" : v.version)}>
                    Predogled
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
                        }, `Verzija ${v.version} povrnjena v osnutek`)
                      }
                    >
                      Povrni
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
        title={`Objavi ${summary.name}`}
        label="Kaj se je spremenilo? (vidno v zgodovini in revizijski sledi)"
        confirmLabel="Objavi"
        onCancel={() => setDialog(null)}
        onConfirm={(comment) => {
          setDialog(null);
          void run(() => api.publishTemplate(summary.id, comment), "Objavljeno — uporabniki dobijo novo verzijo");
        }}
      />
      <ConfirmDialog
        open={dialog === "delete"}
        title="Izbriši podpis?"
        danger
        confirmLabel="Izbriši"
        onCancel={() => setDialog(null)}
        onConfirm={() => {
          setDialog(null);
          void api
            .deleteTemplate(summary.id)
            .then(async () => {
              notify("Podpis izbrisan");
              await reloadOrganizations();
              navigate(`/organizations/${summary.organizationId}`);
            })
            .catch(fail);
        }}
      >
        Podpis <b>{summary.name}</b> in vsa njegova zgodovina bosta trajno izbrisana. Podpisa, ki ga uporablja pravilo, ni mogoče izbrisati.
      </ConfirmDialog>
    </div>
  );
}
