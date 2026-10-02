import {
  Badge,
  Button,
  Combobox,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Option,
  Textarea,
  Tree,
  TreeItem,
  TreeItemLayout,
} from "@fluentui/react-components";
import { BuildingRegular } from "@fluentui/react-icons";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { useI18n } from "../i18n";
import { usePortal } from "../lib/context";
import { buildTree, statusLabelKeys, type OrganizationNode } from "../lib/roles";
import type { DirectoryUser, TemplateSummary } from "../lib/types";

/**
 * Prikaz HTML podpisa v iframe (sandbox brez skript). allow-same-origin omogoči merjenje višine,
 * skripte v podpisu pa se ne izvedejo, ker allow-scripts ni dovoljen.
 */
export function SignatureFrame({
  html,
  minHeight = 120,
  title,
  width,
  dark = false,
  mail = false,
}: {
  html: string;
  minHeight?: number;
  title?: string;
  /** Širina okvirja v px (npr. 360 za telefon); prazno = celotna širina. */
  width?: number;
  /** Temno ozadje, da se vidi, kako se podpis (npr. logotip s prozornim ozadjem) obnese v temnem načinu. */
  dark?: boolean;
  /** Podpis v ogrodju e-pošte (pozdrav in besedilo nad njim). */
  mail?: boolean;
}) {
  const { t } = useI18n();
  const ref = useRef<HTMLIFrameElement>(null);
  const [height, setHeight] = useState(minHeight);
  const background = dark ? "#1f1f1f" : "#fff";
  const color = dark ? "#e5e7eb" : "#1f2937";
  const content = mail
    ? `<p style="margin:0 0 12px">${t("frame.mail.hello")}</p><p style="margin:0 0 12px">${t("frame.mail.body")}</p><p style="margin:0 0 16px">${t("frame.mail.regards")}</p>${html}`
    : html;
  const doc = `<!doctype html><meta charset="utf-8"><body style="margin:16px;background:${background};color:${color};font-family:Calibri,Arial,sans-serif;font-size:14px">${content}</body>`;

  const measure = () => {
    const body = ref.current?.contentDocument?.body;
    if (body) setHeight(Math.max(minHeight, body.scrollHeight + 32));
  };

  return (
    <iframe
      ref={ref}
      className="preview-frame"
      sandbox="allow-same-origin"
      srcDoc={doc}
      title={title ?? t("frame.defaultTitle")}
      style={{ height, ...(width ? { width, maxWidth: "100%", boxSizing: "border-box", margin: "0 auto", borderLeft: "1px solid var(--colorNeutralStroke2)", borderRight: "1px solid var(--colorNeutralStroke2)" } : {}), background }}
      onLoad={measure}
    />
  );
}

export function StatusBadges({ template }: { template: TemplateSummary }) {
  const { t } = useI18n();
  const color = template.status === "Live" ? "success" : template.status === "Disabled" ? "danger" : "informative";
  return (
    <div className="badges">
      <Badge appearance="filled" color={color}>
        {t(statusLabelKeys[template.status])}
        {template.publishedVersion ? ` · v${template.publishedVersion}` : ""}
      </Badge>
      {template.reviewRequested && (
        <Badge appearance="tint" color="warning">
          {t("badge.inReview")}
        </Badge>
      )}
      {template.hasUnpublishedChanges && template.publishedVersion !== null && !template.reviewRequested && (
        <Badge appearance="tint" color="informative">
          {t("badge.unpublishedChanges")}
        </Badge>
      )}
    </div>
  );
}

export function OrganizationTree({ selectedId, onSelect }: { selectedId?: string; onSelect: (id: string) => void }) {
  const { organizations } = usePortal();
  const { t } = useI18n();
  const roots = buildTree(organizations);

  const renderNode = (node: OrganizationNode): ReactNode => (
    <TreeItem key={node.id} itemType={node.children.length ? "branch" : "leaf"} value={node.id}>
      <TreeItemLayout
        iconBefore={<BuildingRegular />}
        aside={<span className="muted">{node.templateCount || ""}</span>}
        onClick={() => onSelect(node.id)}
        style={node.id === selectedId ? { fontWeight: 600, background: "var(--colorNeutralBackground1Selected)" } : undefined}
      >
        {node.name}
      </TreeItemLayout>
      {node.children.length > 0 && <Tree>{node.children.map(renderNode)}</Tree>}
    </TreeItem>
  );

  if (roots.length === 0) return <p className="muted">{t("tree.empty")}</p>;

  return (
    <Tree aria-label={t("tree.label")} defaultOpenItems={organizations.map((o) => o.id)}>
      {roots.map(renderNode)}
    </Tree>
  );
}

/** Iskanje oseb v imeniku (Entra ID / AD). Dovoljen je tudi poljuben vpis UPN. */
export function PersonPicker({
  value,
  onChange,
  label,
  placeholder,
  allowFreeform = true,
}: {
  value: string;
  onChange: (upn: string, user?: DirectoryUser) => void;
  label?: string;
  placeholder?: string;
  allowFreeform?: boolean;
}) {
  const { api } = usePortal();
  const { t } = useI18n();
  const [query, setQuery] = useState(value);
  const [options, setOptions] = useState<DirectoryUser[]>([]);
  // Seznam predlogov krmilimo sami: odpre se ob vsaki spremembi besedila (tudi lepljenju), ne le ob tipkah.
  const [open, setOpen] = useState(false);

  // Spremembo vrednosti od starša (npr. izpraznitev po dodelitvi) zaznamo MED IZRISOM, ne v efektu:
  // efekt ob prvem prikazu se izvede z zamikom in bi prepisal besedilo, ki ga je uporabnik medtem že vpisal.
  const [lastValue, setLastValue] = useState(value);
  if (value !== lastValue) {
    setLastValue(value);
    setQuery(value);
  }
  const emit = (upn: string, user?: DirectoryUser) => {
    setLastValue(upn);
    onChange(upn, user);
  };

  useEffect(() => {
    const handle = setTimeout(() => {
      api
        .directory(query, 15)
        .then(setOptions)
        .catch(() => setOptions([]));
    }, 200);
    return () => clearTimeout(handle);
  }, [api, query]);

  return (
    <Field label={label ?? t("picker.label")}>
      <Combobox
        freeform={allowFreeform}
        placeholder={placeholder ?? t("picker.placeholder")}
        value={query}
        open={open && options.length > 0}
        onOpenChange={(_, data) => setOpen(data.open)}
        onChange={(e) => {
          setQuery(e.target.value);
          setOpen(true);
          if (allowFreeform) emit(e.target.value.trim());
        }}
        onOptionSelect={(_, data) => {
          const user = options.find((o) => o.upn === data.optionValue);
          if (data.optionValue) {
            setQuery(data.optionValue);
            setOpen(false);
            emit(data.optionValue, user);
          }
        }}
      >
        {options.map((user) => (
          <Option key={user.upn} value={user.upn} text={user.upn}>
            <div>
              <div>{user.displayName}</div>
              <div className="muted" style={{ fontSize: 12 }}>
                {user.upn}
                {user.jobTitle ? ` · ${user.jobTitle}` : ""}
              </div>
            </div>
          </Option>
        ))}
      </Combobox>
    </Field>
  );
}

export function ConfirmDialog({
  open,
  title,
  children,
  confirmLabel,
  danger = false,
  onConfirm,
  onCancel,
}: {
  open: boolean;
  title: string;
  children: ReactNode;
  confirmLabel?: string;
  danger?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  return (
    <Dialog open={open} onOpenChange={(_, d) => !d.open && onCancel()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{title}</DialogTitle>
          <DialogContent>{children}</DialogContent>
          <DialogActions>
            <Button onClick={onCancel}>{t("common.cancel")}</Button>
            <Button
              appearance="primary"
              style={danger ? { background: "var(--colorPaletteRedBackground3)" } : undefined}
              onClick={onConfirm}
            >
              {confirmLabel ?? t("common.confirm")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}

export function CommentDialog({
  open,
  title,
  label,
  confirmLabel,
  onConfirm,
  onCancel,
}: {
  open: boolean;
  title: string;
  label: string;
  confirmLabel: string;
  onConfirm: (comment: string) => void;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const [comment, setComment] = useState("");
  useEffect(() => {
    if (open) setComment("");
  }, [open]);

  return (
    <Dialog open={open} onOpenChange={(_, d) => !d.open && onCancel()}>
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{title}</DialogTitle>
          <DialogContent>
            <Field label={label}>
              <Textarea value={comment} onChange={(_, d) => setComment(d.value)} resize="vertical" />
            </Field>
          </DialogContent>
          <DialogActions>
            <Button onClick={onCancel}>{t("common.cancel")}</Button>
            <Button appearance="primary" onClick={() => onConfirm(comment)}>
              {confirmLabel}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
