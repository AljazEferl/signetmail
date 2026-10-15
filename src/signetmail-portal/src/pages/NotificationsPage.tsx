import { Body1, Caption1, MessageBar, MessageBarBody, Spinner } from "@fluentui/react-components";
import { Link } from "react-router-dom";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import type { PortalNotification } from "../lib/types";

/** Kaj čaka na vas: osnutki za pregled, kampanje za potrditev, težave z imenikom ali licenco. */
export function NotificationsPage() {
  const { t, formatDateTime } = useI18n();
  const { api } = usePortal();
  const items = useLoad(() => api.notifications(), []);

  const text = (n: PortalNotification) => {
    switch (n.kind) {
      case "review":
        return t("notifications.review", { name: n.subject, who: n.actor ?? "" });
      case "campaign":
        return t("notifications.campaign", { name: n.subject, who: n.actor ?? "" });
      case "sync":
        return t("notifications.sync", { error: n.subject });
      default:
        return t("notifications.license");
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("notifications.title")}</h1>
          <Caption1 className="muted">{t("notifications.subtitle")}</Caption1>
        </div>
      </div>
      {items.loading && <Spinner />}
      {items.error && (
        <MessageBar intent="error">
          <MessageBarBody>{items.error}</MessageBarBody>
        </MessageBar>
      )}
      {items.data?.length === 0 && <Body1 className="muted">{t("notifications.empty")}</Body1>}
      {items.data && items.data.length > 0 && (
        <div className="panel">
          <table className="simple">
            <tbody>
              {items.data.map((n, i) => (
                <tr key={`${n.kind}-${i}`}>
                  <td>
                    <Link to={n.link}>{text(n)}</Link>
                  </td>
                  <td style={{ width: 180 }}>{n.whenUtc ? <Caption1 className="muted">{formatDateTime(n.whenUtc)}</Caption1> : null}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
