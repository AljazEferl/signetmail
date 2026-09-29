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
import { AddRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { OrganizationTree, SignatureFrame, StatusBadges } from "../components/common";
import { usePortal, useLoad } from "../lib/context";
import { atLeast, formatDate, roleLabels, slugify } from "../lib/roles";
import type { TemplateSummary } from "../lib/types";

export function SignaturesPage() {
  const { organizations, api } = usePortal();
  const params = useParams();
  const navigate = useNavigate();
  const organizationId = params.organizationId ?? organizations.find((o) => o.parentId === null && o.role !== "None")?.id ?? organizations.find((o) => o.role !== "None")?.id ?? organizations[0]?.id;
  const organization = organizations.find((o) => o.id === organizationId);
  const templates = useLoad(() => (organizationId ? api.templates(organizationId) : Promise.resolve([])), [organizationId]);
  const [creating, setCreating] = useState(false);

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Podpisi</h1>
          <Caption1 className="muted">Izberite organizacijo; podpisi višjih organizacij so na voljo tudi podrejenim.</Caption1>
        </div>
      </div>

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
                  Vaša vloga: {roleLabels[organization.role]}
                </Caption1>
              </div>
              {atLeast(organization.role, "Editor") && (
                <Button appearance="primary" icon={<AddRegular />} onClick={() => setCreating(true)}>
                  Nov podpis
                </Button>
              )}
            </div>
          )}

          {templates.loading && <Spinner label="Nalagam podpise …" />}
          {templates.error && (
            <MessageBar intent="error">
              <MessageBarBody>{templates.error}</MessageBarBody>
            </MessageBar>
          )}
          {templates.data && templates.data.length === 0 && <Body1 className="muted">V tej organizaciji ni podpisov, ki bi jih lahko videli.</Body1>}

          <div className="signature-grid">
            {templates.data?.map((template) => (
              <SignatureCard key={template.id} template={template} onOpen={() => navigate(`/templates/${template.id}`)} />
            ))}
          </div>
        </div>
      </div>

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
      aria-label={`Odpri podpis ${template.name}`}
    >
      <div className="thumb">{preview.data ? <SignatureFrame html={preview.data.html} minHeight={227} title={template.name} /> : preview.error ? <p className="muted" style={{ padding: 16 }}>{preview.error}</p> : null}</div>
      <div className="meta">
        <Subtitle2>{template.name}</Subtitle2>
        {template.description && <Caption1 className="muted">{template.description}</Caption1>}
        <StatusBadges template={template} />
        <Caption1 className="muted">
          Spremenjeno {formatDate(template.updatedUtc)}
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
          <DialogTitle>Nov podpis</DialogTitle>
          <DialogContent className="stack">
            <Field label="Ime" required>
              <Input
                value={name}
                onChange={(_, d) => {
                  setName(d.value);
                  if (!slugTouched) setSlug(slugify(d.value));
                }}
                placeholder="npr. Primer vizitka – slovensko"
              />
            </Field>
            <Field label="Kratko ime (slug)" hint="Unikatno; male črke, številke in vezaji." required>
              <Input
                value={slug}
                onChange={(_, d) => {
                  setSlugTouched(true);
                  setSlug(d.value);
                }}
              />
            </Field>
            <Field label="Opis">
              <Input value={description} onChange={(_, d) => setDescription(d.value)} />
            </Field>
            <Field label="Začni iz" hint="Kopija obstoječega podpisa ali prazen začetni podpis.">
              <Select value={copyFrom} onChange={(_, d) => setCopyFrom(d.value)}>
                <option value="">Začetni podpis</option>
                {sources.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.name} ({s.slug})
                  </option>
                ))}
              </Select>
            </Field>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>Prekliči</Button>
            <Button appearance="primary" disabled={!name.trim() || !slug.trim() || busy} onClick={() => void create()}>
              Ustvari
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
