import { Button, Caption1, MessageBar, MessageBarBody, Spinner } from "@fluentui/react-components";
import { ArrowSyncRegular } from "@fluentui/react-icons";
import { useState } from "react";
import { Link } from "react-router-dom";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";

/** Nadzorna plošča: koliko ljudi dobi podpis, prek katerega kanala, in kaj je objavljeno. */
export function OverviewPage() {
  const { t, formatDateTime } = useI18n();
  const { api, notify, fail } = usePortal();
  const overview = useLoad(() => api.overview(), []);
  const o = overview.data;
  const [syncing, setSyncing] = useState(false);
  const percent = (part: number, whole: number) => (whole > 0 ? Math.round((part / whole) * 100) : 0);

  // Imenik se sicer osveži sam vsako uro; gumb je za trenutke, ko je naziv ali telefon pravkar popravljen v imeniku.
  const syncNow = async () => {
    setSyncing(true);
    try {
      const result = await api.syncDirectory();
      if (result.error) fail(result.error);
      else notify(t("overview.syncDone", { n: result.directoryUsers }));
      overview.reload();
    } catch (error) {
      fail(error);
    } finally {
      setSyncing(false);
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("overview.title")}</h1>
          <Caption1 className="muted">{t("overview.subtitle")}</Caption1>
        </div>
      </div>

      {overview.loading && <Spinner />}
      {overview.error && (
        <MessageBar intent="error">
          <MessageBarBody>{overview.error}</MessageBarBody>
        </MessageBar>
      )}
      {o && (
        <>
          {o.syncError && (
            <MessageBar intent="warning" style={{ marginBottom: 16 }}>
              <MessageBarBody>{t("overview.syncError", { error: o.syncError })}</MessageBarBody>
            </MessageBar>
          )}
          <div className="stats">
            <div className="stat">
              <Caption1 className="muted">{t("overview.users")}</Caption1>
              <div className="stat-value">{o.directoryUsers}</div>
              <Caption1 className="muted">{o.lastSyncUtc ? `${t("overview.sync")} ${formatDateTime(o.lastSyncUtc)}` : t("overview.syncNever")}</Caption1>
              <div style={{ marginTop: 8 }}>
                <Button
                  size="small"
                  icon={<ArrowSyncRegular />}
                  disabled={syncing}
                  onClick={syncNow}
                  title={t("overview.syncNowHint")}
                >
                  {syncing ? t("overview.syncing") : t("overview.syncNow")}
                </Button>
              </div>
            </div>
            <div className="stat">
              <Caption1 className="muted">{t("overview.withSignature")}</Caption1>
              <div className="stat-value">
                {o.usersWithSignature} <small>{percent(o.usersWithSignature, o.directoryUsers)} %</small>
              </div>
              <div className="meter" aria-hidden="true">
                <span style={{ width: `${percent(o.usersWithSignature, o.directoryUsers)}%` }} />
              </div>
              {o.directoryUsers > o.usersWithSignature && (
                <Link to="/users?filter=nosignature">{t("overview.withoutSignature", { n: o.directoryUsers - o.usersWithSignature })}</Link>
              )}
            </div>
            <div className="stat">
              <Caption1 className="muted">{t("overview.active")}</Caption1>
              <div className="stat-value">
                {o.activeAny} <small>{percent(o.activeAny, o.usersWithSignature)} %</small>
              </div>
              <div className="meter" aria-hidden="true">
                <span style={{ width: `${percent(o.activeAny, o.usersWithSignature)}%` }} />
              </div>
              <Caption1 className="muted">
                {t("overview.addin")} {o.activeAddin} · {t("overview.agent")} {o.activeAgent}
              </Caption1>
            </div>
          </div>

          <div className="stats small">
            <div className="stat">
              <Caption1 className="muted">{t("overview.signatures")}</Caption1>
              <div className="stat-value">{o.publishedSignatures}</div>
            </div>
            <div className="stat">
              <Caption1 className="muted">{t("overview.rules")}</Caption1>
              <div className="stat-value">{o.rules}</div>
            </div>
            <div className="stat">
              <Caption1 className="muted">{t("overview.campaigns")}</Caption1>
              <div className="stat-value">{o.activeCampaigns}</div>
            </div>
          </div>

          <div className="row" style={{ gap: 8, marginTop: 20 }}>
            <Link to="/users">
              <Button appearance="primary">{t("overview.showUsers")}</Button>
            </Link>
            {o.usersWithSignature > o.activeAny && (
              <Link to="/users?filter=inactive">
                <Button>{t("overview.showInactive")}</Button>
              </Link>
            )}
          </div>
        </>
      )}
    </div>
  );
}
