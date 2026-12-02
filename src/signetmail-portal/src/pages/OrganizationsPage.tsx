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
  Select,
  Subtitle2,
  Textarea,
} from "@fluentui/react-components";
import { AddRegular, ArrowUploadRegular, DeleteRegular, SaveRegular } from "@fluentui/react-icons";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { PersonalFieldsPanel } from "../components/PersonalFieldsPanel";
import { useI18n, type MessageKey } from "../i18n";
import { ConfirmDialog, OrganizationTree } from "../components/common";
import { usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree, roleLabelKeys, slugify } from "../lib/roles";
import type { Organization } from "../lib/types";

/** Znana polja organizacije (org.* v predlogah); dodati je mogoče tudi poljubna. */
const knownFields: { key: string; label: MessageKey; hint?: MessageKey; rawHint?: string; multiline?: boolean }[] = [
  { key: "name", label: "organizations.field.name" },
  { key: "address", label: "organizations.field.address" },
  { key: "website", label: "organizations.field.website", hint: "organizations.field.websiteHint" },
  { key: "websiteUrl", label: "organizations.field.websiteUrl", rawHint: "https://www.primer.si" },
  { key: "logoUrl", label: "organizations.field.logoUrl", hint: "organizations.field.logoUrlHint" },
  { key: "accentColor", label: "organizations.field.accentColor", hint: "organizations.field.accentColorHint" },
  { key: "phone", label: "organizations.field.phone", rawHint: "+386 1 555 01 00" },
  { key: "phoneRegion", label: "organizations.field.phoneRegion", hint: "organizations.field.phoneRegionHint", rawHint: "SI" },
  { key: "linkedinUrl", label: "organizations.field.linkedin", rawHint: "https://www.linkedin.com/company/…" },
  { key: "facebookUrl", label: "organizations.field.facebook", rawHint: "https://www.facebook.com/…" },
  { key: "instagramUrl", label: "organizations.field.instagram", rawHint: "https://www.instagram.com/…" },
  { key: "youtubeUrl", label: "organizations.field.youtube", rawHint: "https://www.youtube.com/@…" },
  { key: "xUrl", label: "organizations.field.x", rawHint: "https://x.com/…" },
  { key: "disclaimer", label: "organizations.field.disclaimer", hint: "organizations.field.disclaimerHint", multiline: true },
];

export function OrganizationsPage() {
  const { organizations, me } = usePortal();
  const { t } = useI18n();
  const [selectedId, setSelectedId] = useState<string>();
  const [creatingUnder, setCreatingUnder] = useState<string | null | undefined>(undefined);

  useEffect(() => {
    if (!selectedId && organizations.length) {
      setSelectedId(organizations.find((o) => o.role !== "None")?.id ?? organizations[0].id);
    }
  }, [organizations, selectedId]);

  const selected = organizations.find((o) => o.id === selectedId);

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("organizations.title")}</h1>
          <Caption1 className="muted">{t("organizations.intro")}</Caption1>
        </div>
        {me.isOwner && (
          <Button icon={<AddRegular />} onClick={() => setCreatingUnder(null)}>
            {t("organizations.newTopLevel")}
          </Button>
        )}
      </div>

      <div className="split">
        <div className="panel panel-pad">
          <OrganizationTree selectedId={selectedId} onSelect={setSelectedId} />
        </div>
        {selected ? (
          <OrganizationEditor key={selected.id} organization={selected} onCreateChild={() => setCreatingUnder(selected.id)} onDeleted={() => setSelectedId(undefined)} />
        ) : (
          <Body1 className="muted">{t("organizations.selectPrompt")}</Body1>
        )}
      </div>

      {me.isOwner && <PersonalFieldsPanel />}

      <NewOrganizationDialog parentId={creatingUnder} onClose={() => setCreatingUnder(undefined)} onCreated={(id) => setSelectedId(id)} />
    </div>
  );
}

function OrganizationEditor({ organization, onCreateChild, onDeleted }: { organization: Organization; onCreateChild: () => void; onDeleted: () => void }) {
  const { api, organizations, reloadOrganizations, notify, fail, me } = usePortal();
  const { t } = useI18n();
  const canEdit = atLeast(organization.role, "Admin");
  const [name, setName] = useState(organization.name);
  const [parentId, setParentId] = useState(organization.parentId ?? "");
  const [fields, setFields] = useState<Record<string, string>>(organization.fields);
  const [newKey, setNewKey] = useState("");
  const [deleting, setDeleting] = useState(false);

  const parent = organizations.find((o) => o.id === organization.parentId);
  const inherited = parent?.effectiveFields ?? {};
  const customKeys = Object.keys(fields).filter((k) => !knownFields.some((f) => f.key === k));

  // Premik: samo pod organizacije, kjer je Admin, in ne pod lastne potomce.
  const descendants = useMemo(() => {
    const result = new Set<string>([organization.id]);
    let added = true;
    while (added) {
      added = false;
      for (const o of organizations) {
        if (o.parentId && result.has(o.parentId) && !result.has(o.id)) {
          result.add(o.id);
          added = true;
        }
      }
    }
    return result;
  }, [organizations, organization.id]);
  const parentOptions = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Admin") && !descendants.has(o.id));

  const save = async () => {
    try {
      await api.updateOrganization(organization.id, { name, parentId: parentId || null, fields });
      await reloadOrganizations();
      notify(t("organizations.toast.saved"));
    } catch (error) {
      fail(error);
    }
  };

  const setField = (key: string, value: string) => setFields({ ...fields, [key]: value });
  const fileInput = useRef<HTMLInputElement>(null);
  const [uploading, setUploading] = useState(false);

  const upload = async (file: File) => {
    setUploading(true);
    try {
      const { url } = await api.uploadLogo(organization.id, file);
      // Samo v obrazcu; v podpisih velja šele po "Shrani".
      setField("logoUrl", url);
      notify(t("organizations.toast.logoUploaded"));
    } catch (error) {
      fail(error);
    } finally {
      setUploading(false);
    }
  };
  const removeField = (key: string) => {
    const next = { ...fields };
    delete next[key];
    setFields(next);
  };

  return (
    <div className="panel panel-pad stack">
      <div className="page-header" style={{ marginBottom: 0 }}>
        <div>
          <Subtitle2>{organization.name}</Subtitle2>
          <Caption1 className="muted" style={{ display: "block" }}>
            {t("organizations.roleLine", { slug: organization.slug, role: t(roleLabelKeys[organization.role]) })}
          </Caption1>
        </div>
        {canEdit && (
          <div className="toolbar">
            <Button icon={<AddRegular />} onClick={onCreateChild}>
              {t("organizations.newChild")}
            </Button>
            <Button icon={<DeleteRegular />} aria-label={t("organizations.delete")} onClick={() => setDeleting(true)} />
            <Button appearance="primary" icon={<SaveRegular />} onClick={() => void save()}>
              {t("organizations.save")}
            </Button>
          </div>
        )}
      </div>

      <div className="row">
        <Field label={t("organizations.name")} style={{ flex: 1, minWidth: 220 }}>
          <Input value={name} disabled={!canEdit} onChange={(_, d) => setName(d.value)} />
        </Field>
        <Field label={t("organizations.parent")} style={{ flex: 1, minWidth: 220 }}>
          <Select value={parentId} disabled={!canEdit} onChange={(_, d) => setParentId(d.value)}>
            {(me.isOwner || !organization.parentId) && <option value="">{t("organizations.topLevelOption")}</option>}
            {parentOptions.map((o) => (
              <option key={o.id} value={o.id}>
                {"  ".repeat(o.depth)}
                {o.name}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      <Subtitle2>{t("organizations.dataTitle")}</Subtitle2>
      <Caption1 className="muted">{t("organizations.dataHint")}</Caption1>
      <div className="kv-grid">
        {knownFields.map((f) => (
          <FieldRow
            key={f.key}
            label={t(f.label)}
            code={`org.${f.key}`}
            hint={f.hint ? t(f.hint) : f.rawHint}
            value={fields[f.key] ?? ""}
            inherited={inherited[f.key]}
            disabled={!canEdit}
            onChange={(v) => setField(f.key, v)}
            multiline={f.multiline}
            extra={
              f.key === "logoUrl" && canEdit ? (
                <>
                  <input
                    ref={fileInput}
                    type="file"
                    accept="image/png,image/jpeg,image/gif"
                    aria-label={t("organizations.logoFile")}
                    hidden
                    onChange={(e) => {
                      const file = e.target.files?.[0];
                      e.target.value = "";
                      if (file) void upload(file);
                    }}
                  />
                  <Button icon={<ArrowUploadRegular />} disabled={uploading} onClick={() => fileInput.current?.click()}>
                    {t("organizations.uploadImage")}
                  </Button>
                  {fields.logoUrl && <img src={fields.logoUrl} alt={t("organizations.logoPreview")} style={{ maxHeight: 40, maxWidth: 120, objectFit: "contain" }} />}
                </>
              ) : undefined
            }
          />
        ))}
        {customKeys.map((key) => (
          <FieldRow key={key} label={key} code={`org.${key}`} value={fields[key] ?? ""} inherited={inherited[key]} disabled={!canEdit} onChange={(v) => setField(key, v)} onRemove={() => removeField(key)} />
        ))}
      </div>
      {canEdit && (
        <div className="row">
          <Field label={t("organizations.newField")} hint={t("organizations.newFieldHint")}>
            <Input value={newKey} onChange={(_, d) => setNewKey(d.value.replace(/[^A-Za-z0-9_]/g, ""))} placeholder={t("organizations.newFieldPlaceholder")} />
          </Field>
          <Button
            icon={<AddRegular />}
            disabled={!newKey || newKey in fields}
            onClick={() => {
              setField(newKey, "");
              setNewKey("");
            }}
          >
            {t("organizations.add")}
          </Button>
        </div>
      )}

      <ConfirmDialog
        open={deleting}
        title={t("organizations.deleteTitle")}
        danger
        confirmLabel={t("organizations.delete")}
        onCancel={() => setDeleting(false)}
        onConfirm={() => {
          setDeleting(false);
          api
            .deleteOrganization(organization.id)
            .then(async () => {
              notify(t("organizations.toast.deleted"));
              await reloadOrganizations();
              onDeleted();
            })
            .catch(fail);
        }}
      >
        {t("organizations.deleteBody")}
      </ConfirmDialog>
    </div>
  );
}

function FieldRow({
  label,
  code,
  hint,
  value,
  inherited,
  disabled,
  onChange,
  onRemove,
  extra,
  multiline,
}: {
  label: string;
  code: string;
  hint?: string;
  value: string;
  inherited?: string;
  disabled: boolean;
  onChange: (value: string) => void;
  onRemove?: () => void;
  extra?: ReactNode;
  multiline?: boolean;
}) {
  const { t } = useI18n();
  return (
    <>
      <div>
        <Body1>{label}</Body1>
        <Caption1 className="muted" style={{ display: "block" }}>
          {`{{ ${code} }}`}
        </Caption1>
      </div>
      {multiline ? (
        <Textarea value={value} disabled={disabled} placeholder={inherited || hint || ""} resize="vertical" rows={3} onChange={(_, d) => onChange(d.value)} />
      ) : (
        <Input value={value} disabled={disabled} placeholder={inherited || hint || ""} onChange={(_, d) => onChange(d.value)} />
      )}
      {extra ? (
        <div style={{ display: "flex", alignItems: "center", gap: 8 }}>{extra}</div>
      ) : onRemove && !disabled ? (
        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={t("organizations.removeField", { label })} onClick={onRemove} />
      ) : (
        <span />
      )}
    </>
  );
}

function NewOrganizationDialog({ parentId, onClose, onCreated }: { parentId: string | null | undefined; onClose: () => void; onCreated: (id: string) => void }) {
  const { api, organizations, reloadOrganizations, notify, fail } = usePortal();
  const { t } = useI18n();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [touched, setTouched] = useState(false);
  const parent = organizations.find((o) => o.id === parentId);

  useEffect(() => {
    if (parentId === undefined) return;
    setName("");
    setSlug("");
    setTouched(false);
  }, [parentId]);

  const create = async () => {
    try {
      const created = await api.createOrganization({ name, slug, parentId: parentId ?? null, fields: { name } });
      await reloadOrganizations();
      notify(t("organizations.toast.created"));
      onClose();
      onCreated(created.id);
    } catch (error) {
      fail(error);
    }
  };

  return (
    <Dialog open={parentId !== undefined} onOpenChange={(_, d) => !d.open && onClose()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{parent ? t("organizations.newUnder", { name: parent.name }) : t("organizations.newTopLevelTitle")}</DialogTitle>
          <DialogContent className="stack">
            <Field label={t("organizations.name")} required>
              <Input
                value={name}
                onChange={(_, d) => {
                  setName(d.value);
                  if (!touched) setSlug(slugify(d.value));
                }}
                placeholder={t("organizations.namePlaceholder")}
              />
            </Field>
            <Field label={t("organizations.slug")} required hint={t("organizations.slugHint")}>
              <Input
                value={slug}
                onChange={(_, d) => {
                  setTouched(true);
                  setSlug(d.value);
                }}
              />
            </Field>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t("common.cancel")}</Button>
            <Button appearance="primary" disabled={!name.trim() || !slug.trim()} onClick={() => void create()}>
              {t("organizations.create")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
