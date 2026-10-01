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
  Subtitle2,
  Switch,
} from "@fluentui/react-components";
import { AddRegular, ArrowDownloadRegular, CheckmarkRegular, ArrowUploadRegular, DataBarVerticalRegular, DeleteRegular, EditRegular } from "@fluentui/react-icons";
import { useEffect, useRef, useState } from "react";
import { ConfirmDialog } from "../components/common";
import { useI18n, type I18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import { atLeast, buildTree, flattenTree } from "../lib/roles";
import { fromLocalInput, toLocalInput } from "../lib/schedule";
import type { Campaign, CampaignInput, CampaignState, CampaignStats } from "../lib/types";

const stateColors: Record<CampaignState, "success" | "informative" | "danger" | "subtle" | "warning"> = {
  Pending: "warning",
  Active: "success",
  Scheduled: "informative",
  Ended: "danger",
  Disabled: "subtle",
};

/** Delež klikov v odstotkih (npr. "3,2 %"); brez vstavitev ni deleža. */
export function clickRate(clicks: number, served: number, locale?: string): string {
  if (served <= 0) return "–";
  return `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format((clicks / served) * 100)} %`;
}

function audience(c: Campaign, t: I18n["t"]): string {
  const parts = [c.companyName, c.department, c.upnSuffix].filter(Boolean) as string[];
  const who = parts.length ? parts.join(" · ") : t("campaigns.who.all");
  return c.includeInReplies ? `${who} · ${t("campaigns.who.replies")}` : who;
}

function windowText(c: Campaign, t: I18n["t"], formatDateTime: I18n["formatDateTime"]): string {
  if (c.state === "Scheduled" && c.startsUtc) return t("campaigns.startsOn", { date: formatDateTime(c.startsUtc) });
  if (c.state === "Ended" && c.endsUtc) return t("campaigns.endedOn", { date: formatDateTime(c.endsUtc) });
  if (c.endsUtc) return t("campaigns.endsOn", { date: formatDateTime(c.endsUtc) });
  return "";
}

export function CampaignsPage() {
  const { t, formatDateTime, locale } = useI18n();
  const { api, organizations, notify, fail } = usePortal();
  const campaigns = useLoad(() => api.campaigns(), []);
  const [editing, setEditing] = useState<Campaign | "new" | null>(null);
  const [deleting, setDeleting] = useState<Campaign | null>(null);
  const [viewing, setViewing] = useState<Campaign | null>(null);
  const approve = (campaign: Campaign) =>
    api
      .approveCampaign(campaign.id)
      .then(() => {
        notify(t("campaigns.approved"));
        campaigns.reload();
      })
      .catch(fail);
  const canCreate = organizations.some((o) => atLeast(o.role, "Editor"));

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("campaigns.title")}</h1>
          <Caption1 className="muted">{t("campaigns.intro")}</Caption1>
        </div>
        {canCreate && (
          <Button appearance="primary" icon={<AddRegular />} onClick={() => setEditing("new")}>
            {t("campaigns.new")}
          </Button>
        )}
      </div>
      <MessageBar intent="info">
        <MessageBarBody>{t("campaigns.privacy")}</MessageBarBody>
      </MessageBar>

      {campaigns.loading && <Spinner />}
      {campaigns.error && (
        <MessageBar intent="error">
          <MessageBarBody>{campaigns.error}</MessageBarBody>
        </MessageBar>
      )}
      {campaigns.data?.length === 0 && <Body1 className="muted">{t("campaigns.empty")}</Body1>}

      {campaigns.data && campaigns.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <thead>
              <tr>
                <th>{t("campaigns.col.campaign")}</th>
                <th>{t("campaigns.col.state")}</th>
                <th>{t("campaigns.col.who")}</th>
                <th style={{ textAlign: "right" }}>{t("campaigns.col.served")}</th>
                <th style={{ textAlign: "right" }}>{t("campaigns.col.clicks")}</th>
                <th style={{ textAlign: "right" }}>{t("campaigns.col.ctr")}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {campaigns.data.map((c) => (
                <tr key={c.id}>
                  <td>
                    <div style={{ display: "flex", gap: 12, alignItems: "center" }}>
                      <img src={c.bannerUrl} alt="" style={{ width: 96, maxHeight: 40, objectFit: "contain", background: "#f3f4f6", borderRadius: 4 }} />
                      <div>
                        <b>{c.name}</b>
                        <Caption1 className="muted" style={{ display: "block" }}>
                          {c.organizationName}
                        </Caption1>
                      </div>
                    </div>
                  </td>
                  <td>
                    <Badge appearance="tint" color={stateColors[c.state]}>
                      {t(`campaigns.state.${c.state}`)}
                    </Badge>
                    {c.state === "Pending" && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {t("campaigns.pendingHint")}
                      </Caption1>
                    )}
                    {c.approvedBy && c.approvedBy !== "system" && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {t("campaigns.approvedBy", { name: c.approvedBy })}
                      </Caption1>
                    )}
                    {windowText(c, t, formatDateTime) && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {windowText(c, t, formatDateTime)}
                      </Caption1>
                    )}
                  </td>
                  <td>{audience(c, t)}</td>
                  <td style={{ textAlign: "right" }}>{c.served.toLocaleString(locale)}</td>
                  <td style={{ textAlign: "right" }}>{c.clicks.toLocaleString(locale)}</td>
                  <td style={{ textAlign: "right" }}>{clickRate(c.clicks, c.served, locale)}</td>
                  <td style={{ textAlign: "right", whiteSpace: "nowrap" }}>
                    <Button size="small" appearance="subtle" icon={<DataBarVerticalRegular />} aria-label={t("campaigns.stats")} onClick={() => setViewing(c)} />
                    {c.canApprove && c.state === "Pending" && (
                      <Button size="small" appearance="primary" icon={<CheckmarkRegular />} onClick={() => approve(c)}>
                        {t("campaigns.approve")}
                      </Button>
                    )}
                    {c.canEdit && <Button size="small" appearance="subtle" icon={<EditRegular />} aria-label={t("campaigns.edit")} onClick={() => setEditing(c)} />}
                    {c.canDelete && <Button size="small" appearance="subtle" icon={<DeleteRegular />} aria-label={t("campaigns.delete")} onClick={() => setDeleting(c)} />}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <CampaignDialog
        campaign={editing}
        onClose={() => setEditing(null)}
        onSaved={() => {
          setEditing(null);
          campaigns.reload();
        }}
      />
      <StatsDialog campaign={viewing} onClose={() => setViewing(null)} />
      <ConfirmDialog
        open={deleting !== null}
        title={t("campaigns.deleteTitle")}
        danger
        confirmLabel={t("campaigns.delete")}
        onCancel={() => setDeleting(null)}
        onConfirm={() => {
          const campaign = deleting!;
          setDeleting(null);
          api
            .deleteCampaign(campaign.id)
            .then(() => {
              notify(t("campaigns.deleted"));
              campaigns.reload();
            })
            .catch(fail);
        }}
      >
        {deleting ? t("campaigns.deleteBody", { name: deleting.name }) : ""}
      </ConfirmDialog>
    </div>
  );
}

const emptyInput: CampaignInput = { name: "", bannerUrl: "", targetUrl: "", altText: "", includeInReplies: false, enabled: true, priority: null };

function CampaignDialog({ campaign, onClose, onSaved }: { campaign: Campaign | "new" | null; onClose: () => void; onSaved: () => void }) {
  const { api, organizations, fail, notify } = usePortal();
  const { t } = useI18n();
  const administered = flattenTree(buildTree(organizations)).filter((o) => atLeast(o.role, "Editor"));
  const existing = campaign !== "new" ? campaign : null;
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  const fileInput = useRef<HTMLInputElement>(null);

  const [organizationId, setOrganizationId] = useState("");
  const [input, setInput] = useState<CampaignInput>(emptyInput);

  useEffect(() => {
    if (campaign === null) return;
    setOrganizationId(existing?.organizationId ?? administered[0]?.id ?? "");
    setInput(
      existing
        ? {
            name: existing.name,
            bannerUrl: existing.bannerUrl,
            targetUrl: existing.targetUrl,
            altText: existing.altText,
            utmCampaign: existing.utmCampaign,
            includeInReplies: existing.includeInReplies,
            priority: existing.priority,
            enabled: existing.enabled,
            department: existing.department,
            companyName: existing.companyName,
            upnSuffix: existing.upnSuffix,
            startsUtc: existing.startsUtc,
            endsUtc: existing.endsUtc,
          }
        : emptyInput,
    );
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [campaign]);

  const set = (patch: Partial<CampaignInput>) => setInput((current) => ({ ...current, ...patch }));

  const upload = async (file: File | undefined) => {
    if (!file || !organizationId) return;
    try {
      const { url } = await api.uploadLogo(organizationId, file);
      set({ bannerUrl: url });
      notify(t("campaigns.uploaded"));
    } catch (error) {
      fail(error);
    }
  };

  const save = async () => {
    try {
      if (existing) await api.updateCampaign(existing.id, input);
      else await api.createCampaign(organizationId, input);
      notify(t("campaigns.saved"));
      onSaved();
    } catch (error) {
      fail(error);
    }
  };

  const isAdmin = atLeast(organizations.find((o) => o.id === organizationId)?.role, "Admin");
  const ready = input.name.trim() && input.bannerUrl.trim() && input.targetUrl.trim() && input.altText.trim() && organizationId;

  return (
    <Dialog open={campaign !== null} onOpenChange={(_, d) => !d.open && onClose()}>
      <DialogSurface style={{ maxWidth: 720, width: "94vw" }}>
        <DialogBody>
          <DialogTitle>{existing ? t("campaigns.editTitle") : t("campaigns.new")}</DialogTitle>
          <DialogContent className="stack">
            {organizationId && !isAdmin && (
              <MessageBar intent="info">
                <MessageBarBody>{t("campaigns.editorNote")}</MessageBarBody>
              </MessageBar>
            )}
            <Field label={t("campaigns.field.organization")}>
              <Select value={organizationId} disabled={!!existing} onChange={(_, d) => setOrganizationId(d.value)}>
                {administered.map((o) => (
                  <option key={o.id} value={o.id}>
                    {"  ".repeat(o.depth)}
                    {o.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field label={t("campaigns.field.name")} required>
              <Input value={input.name} onChange={(_, d) => set({ name: d.value })} />
            </Field>
            <Field label={t("campaigns.field.banner")} hint={t("campaigns.field.bannerHint")} required>
              <Input value={input.bannerUrl} onChange={(_, d) => set({ bannerUrl: d.value })} />
            </Field>
            <div>
              <input
                ref={fileInput}
                type="file"
                accept="image/png,image/jpeg,image/gif"
                hidden
                aria-label={t("campaigns.upload")}
                onChange={(e) => {
                  void upload(e.target.files?.[0]);
                  e.target.value = "";
                }}
              />
              <Button size="small" icon={<ArrowUploadRegular />} onClick={() => fileInput.current?.click()}>
                {t("campaigns.upload")}
              </Button>
            </div>
            {input.bannerUrl && (
              <div>
                <Caption1 className="muted">{t("campaigns.preview")}</Caption1>
                <img src={input.bannerUrl} alt={input.altText} style={{ display: "block", maxWidth: "100%", maxHeight: 160, border: "1px solid #e5e7eb", borderRadius: 4 }} />
              </div>
            )}
            <Field label={t("campaigns.field.alt")} hint={t("campaigns.field.altHint")} required>
              <Input value={input.altText} onChange={(_, d) => set({ altText: d.value })} />
            </Field>
            <Field label={t("campaigns.field.target")} required>
              <Input value={input.targetUrl} onChange={(_, d) => set({ targetUrl: d.value })} />
            </Field>
            <Field label={t("campaigns.field.utm")} hint={t("campaigns.field.utmHint")}>
              <Input value={input.utmCampaign ?? ""} onChange={(_, d) => set({ utmCampaign: d.value })} />
            </Field>
            <Caption1 className="muted">{t("campaigns.whoGets")}</Caption1>
            <div className="row">
              <Field label={t("campaigns.field.company")} style={{ flex: 1 }}>
                <Input value={input.companyName ?? ""} onChange={(_, d) => set({ companyName: d.value })} />
              </Field>
              <Field label={t("campaigns.field.department")} style={{ flex: 1 }}>
                <Input value={input.department ?? ""} onChange={(_, d) => set({ department: d.value })} />
              </Field>
              <Field label={t("campaigns.field.upnSuffix")} style={{ flex: 1 }}>
                <Input value={input.upnSuffix ?? ""} onChange={(_, d) => set({ upnSuffix: d.value })} />
              </Field>
            </div>
            <Caption1 className="muted">
              <b>{t("campaigns.period")}</b>
            </Caption1>
            <div className="row">
              <Field label={t("campaigns.field.starts")} style={{ flex: 1 }}>
                <Input type="datetime-local" value={toLocalInput(input.startsUtc)} onChange={(_, d) => set({ startsUtc: fromLocalInput(d.value) })} />
              </Field>
              <Field label={t("campaigns.field.ends")} hint={t("campaigns.field.periodHint", { zone })} style={{ flex: 1 }}>
                <Input type="datetime-local" value={toLocalInput(input.endsUtc)} onChange={(_, d) => set({ endsUtc: fromLocalInput(d.value) })} />
              </Field>
            </div>
            <div className="row">
              <Field label={t("campaigns.field.priority")} hint={t("campaigns.field.priorityHint")}>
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
              <Switch label={t("campaigns.field.replies")} checked={input.includeInReplies} onChange={(_, d) => set({ includeInReplies: d.checked })} />
              <Switch label={t("campaigns.enabled")} checked={input.enabled} onChange={(_, d) => set({ enabled: d.checked })} />
            </div>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t("common.cancel")}</Button>
            <Button appearance="primary" disabled={!ready} onClick={() => void save()}>
              {t("campaigns.save")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}

/** Zadnjih `count` dni (UTC) z ničlami za dneve brez podatkov, da graf ne preskakuje dni. */
export function lastDays(data: CampaignStats["days"], count: number, today = new Date()): CampaignStats["days"] {
  const byDay = new Map(data.map((d) => [d.day, d]));
  const result: CampaignStats["days"] = [];
  for (let i = count - 1; i >= 0; i--) {
    const date = new Date(Date.UTC(today.getUTCFullYear(), today.getUTCMonth(), today.getUTCDate() - i));
    const day = date.toISOString().slice(0, 10);
    result.push(byDay.get(day) ?? { day, served: 0, clicks: 0 });
  }
  return result;
}

function Tile({ label, value }: { label: string; value: string }) {
  return (
    <div className="panel" style={{ flex: 1, padding: 12 }}>
      <Caption1 className="muted">{label}</Caption1>
      <div style={{ fontSize: 28, fontWeight: 600 }}>{value}</div>
    </div>
  );
}

function StatsDialog({ campaign, onClose }: { campaign: Campaign | null; onClose: () => void }) {
  const { api, fail } = usePortal();
  const { t, locale } = useI18n();
  const [stats, setStats] = useState<CampaignStats | null>(null);

  useEffect(() => {
    setStats(null);
    if (!campaign) return;
    let cancelled = false;
    api
      .campaignStats(campaign.id, 30)
      .then((s) => !cancelled && setStats(s))
      .catch(fail);
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [campaign?.id, api]);

  const download = async () => {
    if (!campaign) return;
    try {
      const blob = await api.campaignStatsCsv(campaign.id);
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `${campaign.utmCampaign || "kampanja"}-stats.csv`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (error) {
      fail(error);
    }
  };

  const days = stats ? lastDays(stats.days, 30) : [];
  const max = Math.max(1, ...days.map((d) => d.served));
  const width = 600;
  const height = 160;
  const slot = width / Math.max(1, days.length);

  return (
    <Dialog open={campaign !== null} onOpenChange={(_, d) => !d.open && onClose()}>
      <DialogSurface style={{ maxWidth: 760, width: "94vw" }}>
        <DialogBody>
          <DialogTitle>{t("campaigns.stats.title", { name: campaign?.name ?? "" })}</DialogTitle>
          <DialogContent className="stack">
            {!stats && <Spinner />}
            {stats && (
              <>
                <div className="row">
                  <Tile label={t("campaigns.stats.served")} value={stats.served.toLocaleString(locale)} />
                  <Tile label={t("campaigns.stats.clicks")} value={stats.clicks.toLocaleString(locale)} />
                  <Tile label={t("campaigns.stats.ctr")} value={clickRate(stats.clicks, stats.served, locale)} />
                </div>
                <Subtitle2>{t("campaigns.stats.chart")}</Subtitle2>
                {stats.served === 0 && stats.clicks === 0 ? (
                  <Body1 className="muted">{t("campaigns.stats.empty")}</Body1>
                ) : (
                  <svg viewBox={`0 0 ${width} ${height + 22}`} role="img" aria-label={t("campaigns.stats.chart")} style={{ width: "100%", height: "auto" }}>
                    <line x1="0" y1={height} x2={width} y2={height} stroke="#9ca3af" />
                    {days.map((d, i) => {
                      const servedH = (d.served / max) * (height - 8);
                      const clicksH = (d.clicks / max) * (height - 8);
                      const x = i * slot;
                      return (
                        <g key={d.day}>
                          <title>{`${d.day}: ${d.served} / ${d.clicks}`}</title>
                          <rect x={x + 1} y={height - servedH} width={Math.max(1, slot * 0.4)} height={servedH} fill="#93c5fd" />
                          <rect x={x + 1 + slot * 0.45} y={height - clicksH} width={Math.max(1, slot * 0.4)} height={clicksH} fill="#0f766e" />
                        </g>
                      );
                    })}
                    <text x="0" y={height + 16} fontSize="11" fill="#6b7280">
                      {days[0]?.day}
                    </text>
                    <text x={width} y={height + 16} fontSize="11" fill="#6b7280" textAnchor="end">
                      {days.at(-1)?.day}
                    </text>
                  </svg>
                )}
                <div className="row" style={{ gap: 16 }}>
                  <Caption1>
                    <span style={{ color: "#93c5fd" }}>■</span> {t("campaigns.stats.legendServed")}
                  </Caption1>
                  <Caption1>
                    <span style={{ color: "#0f766e" }}>■</span> {t("campaigns.stats.legendClicks")}
                  </Caption1>
                </div>
                <Caption1 className="muted">{t("campaigns.stats.note")}</Caption1>
              </>
            )}
          </DialogContent>
          <DialogActions>
            <Button icon={<ArrowDownloadRegular />} onClick={() => void download()}>
              {t("campaigns.stats.csv")}
            </Button>
            <Button appearance="primary" onClick={onClose}>
              {t("campaigns.close")}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
