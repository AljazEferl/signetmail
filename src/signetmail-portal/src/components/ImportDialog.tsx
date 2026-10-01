import {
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
  Subtitle2,
  Textarea,
} from "@fluentui/react-components";
import { ArrowUploadRegular } from "@fluentui/react-icons";
import { useEffect, useRef, useState, type ClipboardEvent } from "react";
import { useI18n, type MessageKey } from "../i18n";
import { extractHtmlFragment } from "../lib/clipboard";
import { useEditableOrganizations } from "./organizationOptions";
import { usePortal } from "../lib/context";
import { slugify } from "../lib/roles";
import type { ImportResult } from "../lib/types";
import { PersonPicker, SignatureFrame } from "./common";

const noteKeys: Record<string, MessageKey> = {
  "removed.dangerous": "import.note.removed.dangerous",
  "removed.unsupported": "import.note.removed.unsupported",
  unrecognized: "import.note.unrecognized",
  notFound: "import.note.notFound",
  noVariables: "import.note.noVariables",
};

/** Uvoz obstoječega podpisa: prilepi → pretvori → pregled in poročilo → ustvari osnutek. */
export function ImportDialog({
  open,
  organizationId,
  onClose,
  onCreated,
}: {
  open: boolean;
  organizationId: string;
  onClose: () => void;
  onCreated: (id: string) => void;
}) {
  const { t } = useI18n();
  const { api, fail, notify, reloadOrganizations } = usePortal();
  const editable = useEditableOrganizations();
  const fileInput = useRef<HTMLInputElement>(null);

  const [orgId, setOrgId] = useState(organizationId);
  const [html, setHtml] = useState("");
  const [sampleUpn, setSampleUpn] = useState("");
  const [result, setResult] = useState<ImportResult | null>(null);
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [slugTouched, setSlugTouched] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!open) return;
    setOrgId(organizationId);
    setHtml("");
    setSampleUpn("");
    setResult(null);
    setName("");
    setSlug("");
    setSlugTouched(false);
  }, [open, organizationId]);

  const onPaste = (event: ClipboardEvent<HTMLTextAreaElement>) => {
    const pasted = event.clipboardData.getData("text/html");
    if (!pasted) return; // navadno besedilo (npr. HTML koda) ostane, kot je
    event.preventDefault();
    setHtml(extractHtmlFragment(pasted));
  };

  const loadFile = async (file: File | undefined) => {
    if (!file) return;
    setHtml(extractHtmlFragment(await file.text()));
  };

  const convert = async () => {
    setBusy(true);
    try {
      setResult(await api.importSignature({ organizationId: orgId, html, sampleUpn: sampleUpn.trim() || null }));
    } catch (error) {
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  const create = async () => {
    if (!result) return;
    setBusy(true);
    let createdId: string | null = null;
    try {
      createdId = (await api.createTemplate(orgId, { slug, name: name.trim() })).id;
      await api.saveTemplate(createdId, {
        name: name.trim(),
        description: null,
        newHtml: result.html,
        newText: result.text,
        replyHtml: null,
        replyText: null,
      });
      notify(t("import.created"));
      await reloadOrganizations();
      onCreated(createdId);
    } catch (error) {
      // Brez ostanka: ustvarjen podpis z začetno vsebino bi samo zmedel.
      if (createdId) await api.deleteTemplate(createdId).catch(() => undefined);
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  const noteText = (note: { code: string; detail: string | null }) =>
    t(noteKeys[note.code] ?? "import.note.other", { detail: note.detail ?? "" });

  return (
    <Dialog open={open} onOpenChange={(_, d) => !d.open && !busy && onClose()}>
      <DialogSurface style={{ maxWidth: 1040, width: "94vw" }}>
        <DialogBody>
          <DialogTitle>{t("import.title")}</DialogTitle>
          <DialogContent className="stack">
            {!result ? (
              <>
                <Caption1 className="muted">{t("import.intro")}</Caption1>
                <Field label={t("import.paste.label")} hint={t("import.paste.hint")}>
                  <Textarea
                    value={html}
                    onChange={(_, d) => setHtml(d.value)}
                    onPaste={onPaste}
                    resize="vertical"
                    rows={10}
                    style={{ fontFamily: "Consolas, monospace", fontSize: 12 }}
                  />
                </Field>
                <div>
                  <input
                    ref={fileInput}
                    type="file"
                    accept=".htm,.html,.txt,text/html"
                    hidden
                    aria-label={t("import.fileAria")}
                    onChange={(e) => {
                      void loadFile(e.target.files?.[0]);
                      e.target.value = "";
                    }}
                  />
                  <Button size="small" icon={<ArrowUploadRegular />} onClick={() => fileInput.current?.click()}>
                    {t("import.loadFile")}
                  </Button>
                </div>
                <div className="row">
                  <Field label={t("import.organization")} style={{ flex: 1 }}>
                    <Select value={orgId} onChange={(_, d) => setOrgId(d.value)}>
                      {editable.map((o) => (
                        <option key={o.id} value={o.id}>
                          {"  ".repeat(o.depth)}
                          {o.name}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <div style={{ flex: 1 }}>
                    <PersonPicker label={t("import.person")} value={sampleUpn} onChange={setSampleUpn} allowFreeform={false} />
                    <Caption1 className="muted">{t("import.person.hint")}</Caption1>
                  </div>
                </div>
              </>
            ) : (
              <div className="row" style={{ alignItems: "flex-start" }}>
                <div style={{ flex: 1, minWidth: 0 }}>
                  <Subtitle2>{t("import.preview", { name: result.sampleDisplayName })}</Subtitle2>
                  <SignatureFrame html={result.previewHtml} minHeight={200} title={t("import.previewTitle")} />
                </div>
                <div style={{ flex: 1, minWidth: 0 }} className="stack">
                  {result.notes.length > 0 && (
                    <MessageBar intent={result.notes.some((n) => n.code === "removed.dangerous" || n.code === "noVariables") ? "warning" : "info"}>
                      <MessageBarBody>
                        <b>{t("import.notes")}</b>
                        <ul style={{ margin: "4px 0 0", paddingLeft: 18 }}>
                          {result.notes.map((note, i) => (
                            <li key={`${note.code}-${i}`}>{noteText(note)}</li>
                          ))}
                        </ul>
                      </MessageBarBody>
                    </MessageBar>
                  )}
                  {result.replacements.length > 0 && (
                    <div>
                      <Subtitle2>{t("import.replaced")}</Subtitle2>
                      <table className="simple">
                        <thead>
                          <tr>
                            <th>{t("import.col.found")}</th>
                            <th>{t("import.col.variable")}</th>
                            <th>{t("import.col.times")}</th>
                          </tr>
                        </thead>
                        <tbody>
                          {result.replacements.map((r) => (
                            <tr key={r.variable}>
                              <td>{r.source}</td>
                              <td>
                                <code>{r.variable}</code>
                              </td>
                              <td>{r.count}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                  <Field label={t("import.name")} required>
                    <Input
                      value={name}
                      onChange={(_, d) => {
                        setName(d.value);
                        if (!slugTouched) setSlug(slugify(d.value));
                      }}
                    />
                  </Field>
                  <Field label={t("import.slug")}>
                    <Input
                      value={slug}
                      onChange={(_, d) => {
                        setSlug(d.value);
                        setSlugTouched(true);
                      }}
                    />
                  </Field>
                  <Caption1 className="muted">{t("import.draftOnly")}</Caption1>
                </div>
              </div>
            )}
          </DialogContent>
          <DialogActions>
            {busy && <Spinner size="tiny" label={t("import.converting")} />}
            {result ? (
              <>
                <Button disabled={busy} onClick={() => setResult(null)}>
                  {t("import.back")}
                </Button>
                <Button appearance="primary" disabled={busy || !name.trim() || slug.length < 2} onClick={() => void create()}>
                  {t("import.create")}
                </Button>
              </>
            ) : (
              <>
                <Button disabled={busy} onClick={onClose}>
                  {t("common.cancel")}
                </Button>
                <Button appearance="primary" disabled={busy || !html.trim() || !orgId} onClick={() => void convert()}>
                  {t("import.convert")}
                </Button>
              </>
            )}
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
