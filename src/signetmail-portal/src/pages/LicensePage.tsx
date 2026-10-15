import { Badge, Body1, Button, Caption1, Field, MessageBar, MessageBarBody, ProgressBar, Spinner, Textarea } from "@fluentui/react-components";
import { useEffect, useState } from "react";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";

export function LicensePage() {
  const { t, formatDateTime } = useI18n();
  const { api, me, notify, fail } = usePortal();
  const license = useLoad(() => api.license(), []);
  const [key, setKey] = useState("");
  const [busy, setBusy] = useState(false);
  const [telemetry, setTelemetry] = useState<string>("hidden");
  const [received, setReceived] = useState<{ installations: number; activeLast30Days: number } | null>(null);

  useEffect(() => {
    if (!me.isOwner) return;
    api
      .telemetryStatus()
      .then((s) => setTelemetry(s.available ? s.consent : "hidden"))
      .catch(() => setTelemetry("hidden"));
    api
      .telemetrySummary()
      .then(setReceived)
      .catch(() => setReceived(null));
  }, [api, me.isOwner]);

  const apply = async () => {
    setBusy(true);
    try {
      await api.applyLicense(key.trim());
      notify(t("license.apply.done"));
      setKey("");
      license.reload();
    } catch (error) {
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  const data = license.data;
  const used = data?.activeUsers ?? 0;
  const stateColor = data?.state === "Active" ? "success" : data?.state === "Grace" ? "warning" : "danger";

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("license.title")}</h1>
          <Caption1 className="muted">{t("license.subtitle")}</Caption1>
        </div>
      </div>

      {license.loading && <Spinner />}
      {license.error && (
        <MessageBar intent="error">
          <MessageBarBody>{license.error}</MessageBarBody>
        </MessageBar>
      )}

      {data && (
        <>
          {!data.writesAllowed && (
            <MessageBar intent="error">
              <MessageBarBody>{t("license.locked")}</MessageBarBody>
            </MessageBar>
          )}
          {data.state === "Grace" && (
            <MessageBar intent="warning">
              <MessageBarBody>{t("license.graceNote", { days: Math.max(0, data.graceDays + (data.daysLeft ?? 0)) })}</MessageBarBody>
            </MessageBar>
          )}
          {data.overLimit && data.writesAllowed && (
            <MessageBar intent="warning">
              <MessageBarBody>{t(data.kind === "Community" ? "license.overCommunity" : "license.overLimit")}</MessageBarBody>
            </MessageBar>
          )}
          {!data.verificationAvailable && (
            <MessageBar intent="info">
              <MessageBarBody>{t("license.noVerification")}</MessageBarBody>
            </MessageBar>
          )}

          <div className="panel stack" style={{ padding: 16 }}>
            <table className="simple">
              <tbody>
                <tr>
                  <th style={{ width: 200 }}>{t("license.status")}</th>
                  <td>
                    <Badge appearance="tint" color={stateColor}>
                      {t(`license.state.${data.state}`)}
                    </Badge>
                  </td>
                </tr>
                <tr>
                  <th>{t("license.plan")}</th>
                  <td>
                    {t(`license.kind.${data.kind}`)}
                    {data.builtInTrial && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {t(data.kind === "Community" ? "license.community" : "license.builtInTrial", { users: data.maxUsers })}
                      </Caption1>
                    )}
                  </td>
                </tr>
                <tr>
                  <th>{t("license.included")}</th>
                  <td>
                    {data.kind === "Paid" || data.kind === "Internal"
                      ? t("license.included.paid", { date: data.expiresUtc ? formatDateTime(data.expiresUtc) : "—" })
                      : data.proFeatures
                        ? t("license.included.community", { users: data.freeUsers })
                        : t("license.included.communityOver", { users: data.freeUsers })}
                  </td>
                </tr>
                {data.customer && (
                  <tr>
                    <th>{t("license.customer")}</th>
                    <td>{data.customer}</td>
                  </tr>
                )}
                <tr>
                  <th>{t("license.expires")}</th>
                  <td>
                    {data.expiresUtc ? formatDateTime(data.expiresUtc) : t("license.never")}
                    {data.daysLeft !== null && (
                      <Caption1 className="muted" style={{ display: "block" }}>
                        {data.daysLeft >= 0 ? t("license.daysLeft", { days: data.daysLeft }) : t("license.daysAgo", { days: -data.daysLeft })}
                      </Caption1>
                    )}
                  </td>
                </tr>
                <tr>
                  <th>{t("license.users")}</th>
                  <td>
                    <Body1>{data.maxUsers > 0 ? t("license.usersOf", { used, max: data.maxUsers }) : t("license.usersUnlimited", { used })}</Body1>
                    {data.maxUsers > 0 && (
                      <ProgressBar
                        value={Math.min(1, used / data.maxUsers)}
                        color={used > data.maxUsers ? "error" : used > data.maxUsers * 0.9 ? "warning" : "brand"}
                        thickness="large"
                        aria-label={t("license.users")}
                      />
                    )}
                    <Caption1 className="muted" style={{ display: "block" }}>
                      {t("license.usersHint")}
                    </Caption1>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <div className="panel stack" style={{ padding: 16 }}>
            <b>{t("license.apply.title")}</b>
            <Caption1 className="muted">{me.isOwner ? t("license.apply.hint") : t("license.apply.ownerOnly")}</Caption1>
            <Field label={t("license.apply.label")}>
              <Textarea value={key} rows={4} resize="vertical" disabled={!me.isOwner} onChange={(_, d) => setKey(d.value)} style={{ fontFamily: "monospace" }} />
            </Field>
            <div>
              <Button appearance="primary" disabled={!me.isOwner || !key.trim() || busy} onClick={() => void apply()}>
                {t("license.apply.button")}
              </Button>
            </div>
          </div>
          {me.isOwner && telemetry !== "hidden" && (
            <div style={{ display: "flex", flexDirection: "column", gap: 8, marginTop: 24 }}>
              <h2>{t("telemetry.section")}</h2>
              <Caption1 className="muted">{t(`telemetry.state.${telemetry}` as never)}</Caption1>
            </div>
          )}
          {me.isOwner && received && (
            <Caption1 className="muted" style={{ display: "block", marginTop: 8 }}>
              {t("telemetry.summary", { total: received.installations, recent: received.activeLast30Days })}
            </Caption1>
          )}
          {me.isOwner && (
            <div style={{ display: "flex", flexDirection: "column", gap: 8, marginTop: 24 }}>
              <h2>{t("license.export.title")}</h2>
              <Caption1 className="muted">{t("license.export.body")}</Caption1>
              <div>
                <Button
                  onClick={() =>
                    void api
                      .exportData()
                      .then((blob) => {
                        const url = URL.createObjectURL(blob);
                        const link = document.createElement("a");
                        link.href = url;
                        link.download = "signetmail-export.json";
                        link.click();
                        URL.revokeObjectURL(url);
                      })
                      .catch(fail)
                  }
                >
                  {t("license.export.button")}
                </Button>
              </div>
            </div>
          )}
        </>
      )}
    </div>
  );
}
