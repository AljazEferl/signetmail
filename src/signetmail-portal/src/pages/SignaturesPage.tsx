import {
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
  Subtitle2,
} from "@fluentui/react-components";
import { AddRegular, ArrowDownloadRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { OrganizationTree, SignatureFrame, StatusBadges } from "../components/common";
import { ImportDialog } from "../components/ImportDialog";
import { GettingStarted } from "../components/GettingStarted";
import { useI18n } from "../i18n";
import { usePortal, useLoad } from "../lib/context";
import { atLeast, roleLabelKeys, slugify } from "../lib/roles";
import type { TemplateSummary } from "../lib/types";

export function SignaturesPage() {
  const { t } = useI18n();
  const { organizations, api } = usePortal();
  const params = useParams();
  const navigate = useNavigate();
  const organizationId = params.organizationId ?? organizations.find((o) => o.parentId === null && o.role !== "None")?.id ?? organizations.find((o) => o.role !== "None")?.id ?? organizations[0]?.id;
  const organization = organizations.find((o) => o.id === organizationId);
  const templates = useLoad(() => (organizationId ? api.templates(organizationId) : Promise.resolve([])), [organizationId]);
  const [creating, setCreating] = useState(false);
  const [importing, setImporting] = useState(false);

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("signatures.title")}</h1>
          <Caption1 className="muted">{t("signatures.subtitle")}</Caption1>
        </div>
      </div>

      {organizations.some((o) => atLeast(o.role, "Admin")) && <GettingStarted />}

      <div className="split">
        <div className="panel panel-pad">
          <OrganizationTree selectedId={organizationId} onSelect={(id) => navigate(`/organizations/${id}`)} />
        </div>

        <div className="stack">
          {organization && (
            <div className="page-header" style={{ marginBottom: 0 }}>
              <div>
                <Subtitle2>{organization.name}</Subtitle2>
                <Caption1 className="muted" style={{ display: "block" }}>
                  {t("signatures.yourRole", { role: t(roleLabelKeys[organization.role]) })}
                </Caption1>
              </div>
              {atLeast(organization.role, "Editor") && (
                <div className="row">
                  <Button icon={<ArrowDownloadRegular />} onClick={() => setImporting(true)}>
                    {t("import.button")}
                  </Button>
                  <Button appearance="primary" icon={<AddRegular />} onClick={() => setCreating(true)}>
                    {t("signatures.new")}
                  </Button>
                </div>
              )}
            </div>
          )}

          {templates.loading && <Spinner label={t("signatures.loading")} />}
          {templates.error && (
            <MessageBar intent="error">
              <MessageBarBody>{templates.error}</MessageBarBody>
            </MessageBar>
          )}
          {templates.data && templates.data.length === 0 && <Body1 className="muted">{t("signatures.empty")}</Body1>}

          <div className="signature-grid">
            {templates.data?.map((template) => (
              <SignatureCard key={template.id} template={template} onOpen={() => navigate(`/templates/${template.id}`)} />
            ))}
          </div>
        </div>
      </div>

      {organization && (
        <ImportDialog
          open={importing}
          organizationId={organization.id}
          onClose={() => setImporting(false)}
          onCreated={(id) => navigate(`/templates/${id}`)}
        />
      )}

      {organization && (
        <NewTemplateDialog
          open={creating}
          organizationId={organization.id}
          onClose={() => setCreating(false)}
          onCreated={(id) => navigate(`/templates/${id}`)}
        />
      )}
    </div>
  );
}

function SignatureCard({ template, onOpen }: { template: TemplateSummary; onOpen: () => void }) {
  const { t, formatDateTime } = useI18n();
  const { api } = usePortal();
  const preview = useLoad(
    () => api.preview(template.id, { source: template.publishedVersion ? "live" : "draft" }),
    [template.id, template.updatedUtc],
  );

  return (
    <div
      className="signature-card"
      role="button"
      tabIndex={0}
      onClick={onOpen}
      onKeyDown={(e) => (e.key === "Enter" || e.key === " ") && onOpen()}
      aria-label={t("signatures.openAria", { name: template.name })}
    >
      <div className="thumb">{preview.data ? <SignatureFrame html={preview.data.html} minHeight={227} title={template.name} /> : preview.error ? <p className="muted" style={{ padding: 16 }}>{preview.error}</p> : null}</div>
      <div className="meta">
        <Subtitle2>{template.name}</Subtitle2>
        {template.description && <Caption1 className="muted">{template.description}</Caption1>}
        <StatusBadges template={template} />
        <Caption1 className="muted">
          {t("signatures.modified", { date: formatDateTime(template.updatedUtc) })}
          {template.updatedBy ? ` · ${template.updatedBy}` : ""}
        </Caption1>
      </div>
    </div>
  );
}

function NewTemplateDialog({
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
  const { api, organizations, fail, reloadOrganizations } = usePortal();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [slugTouched, setSlugTouched] = useState(false);
  const [description, setDescription] = useState("");
  const [copyFrom, setCopyFrom] = useState("");
  const [sources, setSources] = useState<TemplateSummary[]>([]);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!open) return;
    setName("");
    setSlug("");
    setSlugTouched(false);
    setDescription("");
    setCopyFrom("");
    // Kopirati je mogoče iz katerekoli vidne organizacije.
    Promise.all(organizations.filter((o) => o.templateCount > 0).map((o) => api.templates(o.id).catch(() => [])))
      .then((lists) => setSources(lists.flat()))
      .catch(() => setSources([]));
  }, [open, api, organizations]);

  const create = async () => {
    setBusy(true);
    try {
      const created = await api.createTemplate(organizationId, { name, slug, description, copyFromTemplateId: copyFrom || null });
      await reloadOrganizations();
      onCreated(created.id);
    } catch (error) {
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(_, d) => !d.open && onClose()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{t("signatures.dialog.title")}</DialogTitle>
          <DialogContent className="stack">
            <Field label={t("signatures.dialog.name")} required>
              <Input
                value={name}
                onChange={(_, d) => {
                  setName(d.value);
                  if (!slugTouched) setSlug(slugify(d.value));
                }}
                placeholder={t("signatures.dialog.namePlaceholder")}
              />
            </Field>
            <Field label={t("signatures.dialog.slug")} hint={t("signatures.dialog.slugHint")} required>
              <Input
                value={slug}
                onChange={(_, d) => {
                  setSlugTouched(true);
                  setSlug(d.value);
                }}
              />
            </Field>
            <Field label={t("signatures.dialog.description")}>
              <Input value={description} onChange={(_, d) => setDescription(d.value)} />
            </Field>
            <Field label={t("signatures.dialog.startFrom")} hint={t("signatures.dialog.startFromHint")}>
              <Select value={copyFrom} onChange={(_, d) => setCopyFrom(d.value)}>
                <option value="">{t("signatures.dialog.blank")}</option>
                {sources.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.name} ({s.slug})
                  </option>
                ))}
              </Select>
            </Field>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t("common.cancel")}</Button>
            <Button appearance="primary" disabled={!name.trim() || !slug.trim() || busy} onClick={() => void create()}>
              {t("signatures.dialog.create")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
