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
} from "@fluentui/react-components";
import { AddRegular, ArrowUploadRegular, DeleteRegular, SaveRegular } from "@fluentui/react-icons";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ConfirmDialog, OrganizationTree } from "../components/common";
import { usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree, roleLabels, slugify } from "../lib/roles";
import type { Organization } from "../lib/types";

/** Znana polja organizacije (org.* v predlogah); dodati je mogoče tudi poljubna. */
const knownFields: { key: string; label: string; hint?: string }[] = [
  { key: "name", label: "Ime v podpisu" },
  { key: "address", label: "Naslov" },
  { key: "website", label: "Splet (prikaz)", hint: "npr. www.primer.si" },
  { key: "websiteUrl", label: "Splet (povezava)", hint: "https://www.primer.si" },
  { key: "logoUrl", label: "Logo", hint: "Naložite sliko ali vpišite javni https:// naslov" },
  { key: "accentColor", label: "Barva", hint: "npr. #0f766e" },
];

export function OrganizationsPage() {
  const { organizations, me } = usePortal();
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
          <h1>Organizacije</h1>
          <Caption1 className="muted">Podrejene organizacije podedujejo podatke nadrejene; nastavite samo tisto, kar se razlikuje.</Caption1>
        </div>
        {me.isOwner && (
          <Button icon={<AddRegular />} onClick={() => setCreatingUnder(null)}>
            Organizacija na najvišji ravni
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
          <Body1 className="muted">Izberite organizacijo.</Body1>
        )}
      </div>

      <NewOrganizationDialog parentId={creatingUnder} onClose={() => setCreatingUnder(undefined)} onCreated={(id) => setSelectedId(id)} />
    </div>
  );
}

function OrganizationEditor({ organization, onCreateChild, onDeleted }: { organization: Organization; onCreateChild: () => void; onDeleted: () => void }) {
  const { api, organizations, reloadOrganizations, notify, fail, me } = usePortal();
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
      notify("Organizacija shranjena");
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
      notify("Logotip naložen. Shranite organizacijo, da začne veljati.");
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
            {organization.slug} · vaša vloga: {roleLabels[organization.role]}
          </Caption1>
        </div>
        {canEdit && (
          <div className="toolbar">
            <Button icon={<AddRegular />} onClick={onCreateChild}>
              Podrejena organizacija
            </Button>
            <Button icon={<DeleteRegular />} aria-label="Izbriši" onClick={() => setDeleting(true)} />
            <Button appearance="primary" icon={<SaveRegular />} onClick={() => void save()}>
              Shrani
            </Button>
          </div>
        )}
      </div>

      <div className="row">
        <Field label="Ime" style={{ flex: 1, minWidth: 220 }}>
          <Input value={name} disabled={!canEdit} onChange={(_, d) => setName(d.value)} />
        </Field>
        <Field label="Nadrejena organizacija" style={{ flex: 1, minWidth: 220 }}>
          <Select value={parentId} disabled={!canEdit} onChange={(_, d) => setParentId(d.value)}>
            {(me.isOwner || !organization.parentId) && <option value="">— najvišja raven —</option>}
            {parentOptions.map((o) => (
              <option key={o.id} value={o.id}>
                {"  ".repeat(o.depth)}
                {o.name}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      <Subtitle2>Podatki v podpisih</Subtitle2>
      <Caption1 className="muted">Prazno polje uporabi podedovano vrednost (sivo).</Caption1>
      <div className="kv-grid">
        {knownFields.map((f) => (
          <FieldRow
            key={f.key}
            label={f.label}
            code={`org.${f.key}`}
            hint={f.hint}
            value={fields[f.key] ?? ""}
            inherited={inherited[f.key]}
            disabled={!canEdit}
            onChange={(v) => setField(f.key, v)}
            extra={
              f.key === "logoUrl" && canEdit ? (
                <>
                  <input
                    ref={fileInput}
                    type="file"
                    accept="image/png,image/jpeg,image/gif"
                    aria-label="Datoteka z logotipom"
                    hidden
                    onChange={(e) => {
                      const file = e.target.files?.[0];
                      e.target.value = "";
                      if (file) void upload(file);
                    }}
                  />
                  <Button icon={<ArrowUploadRegular />} disabled={uploading} onClick={() => fileInput.current?.click()}>
                    Naloži sliko
                  </Button>
                  {fields.logoUrl && <img src={fields.logoUrl} alt="Predogled logotipa" style={{ maxHeight: 40, maxWidth: 120, objectFit: "contain" }} />}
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
          <Field label="Novo polje" hint="Uporabite ga v predlogi kot {{ org.ime }}">
            <Input value={newKey} onChange={(_, d) => setNewKey(d.value.replace(/[^A-Za-z0-9_]/g, ""))} placeholder="npr. vatId" />
          </Field>
          <Button
            icon={<AddRegular />}
            disabled={!newKey || newKey in fields}
            onClick={() => {
              setField(newKey, "");
              setNewKey("");
            }}
          >
            Dodaj
          </Button>
        </div>
      )}

      <ConfirmDialog
        open={deleting}
        title="Izbriši organizacijo?"
        danger
        confirmLabel="Izbriši"
        onCancel={() => setDeleting(false)}
        onConfirm={() => {
          setDeleting(false);
          api
            .deleteOrganization(organization.id)
            .then(async () => {
              notify("Organizacija izbrisana");
              await reloadOrganizations();
              onDeleted();
            })
            .catch(fail);
        }}
      >
        Izbrisati je mogoče samo prazno organizacijo (brez podrejenih organizacij, podpisov in pravil).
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
}) {
  return (
    <>
      <div>
        <Body1>{label}</Body1>
        <Caption1 className="muted" style={{ display: "block" }}>
          {`{{ ${code} }}`}
        </Caption1>
      </div>
      <Input value={value} disabled={disabled} placeholder={inherited || hint || ""} onChange={(_, d) => onChange(d.value)} />
      {extra ? (
        <div style={{ display: "flex", alignItems: "center", gap: 8 }}>{extra}</div>
      ) : onRemove && !disabled ? (
        <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={`Odstrani ${label}`} onClick={onRemove} />
      ) : (
        <span />
      )}
    </>
  );
}

function NewOrganizationDialog({ parentId, onClose, onCreated }: { parentId: string | null | undefined; onClose: () => void; onCreated: (id: string) => void }) {
  const { api, organizations, reloadOrganizations, notify, fail } = usePortal();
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
      notify("Organizacija ustvarjena");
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
          <DialogTitle>{parent ? `Nova organizacija pod ${parent.name}` : "Nova organizacija na najvišji ravni"}</DialogTitle>
          <DialogContent className="stack">
            <Field label="Ime" required>
              <Input
                value={name}
                onChange={(_, d) => {
                  setName(d.value);
                  if (!touched) setSlug(slugify(d.value));
                }}
                placeholder="npr. Primer d.o.o."
              />
            </Field>
            <Field label="Kratko ime (slug)" required hint="Unikatno; ne da se spremeniti.">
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
            <Button onClick={onClose}>Prekliči</Button>
            <Button appearance="primary" disabled={!name.trim() || !slug.trim()} onClick={() => void create()}>
              Ustvari
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
