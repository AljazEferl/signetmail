import { Badge, Button, Caption1, MessageBar, MessageBarBody, Spinner } from "@fluentui/react-components";
import { useState } from "react";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";

export function GooglePage() {
  const { t, formatDateTime } = useI18n();
  const { api, me, notify, fail } = usePortal();
  const status = useLoad(() => api.google(), []);
  const [busy, setBusy] = useState(false);

  const push = async (force: boolean) => {
    setBusy(true);
    try {
      await api.googlePush(force);
      notify(t("google.push.done"));
      status.reload();
    } catch (error) {
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  const data = status.data;
  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("google.title")}</h1>
          <Caption1 className="muted">{t("google.subtitle")}</Caption1>
        </div>
      </div>

      {status.loading && <Spinner />}
      {status.error && (
        <MessageBar intent="error">
          <MessageBarBody>{status.error}</MessageBarBody>
        </MessageBar>
      )}

      {data && (
        <div className="panel stack" style={{ padding: 16 }}>
          <table className="simple">
            <tbody>
              <tr>
                <th style={{ width: 200 }}>{t("google.admin")}</th>
                <td>{data.adminEmail ?? "–"}</td>
              </tr>
              <tr>
                <th>{t("google.auto")}</th>
                <td>{data.pushEnabled ? t("google.auto.on") : t("google.auto.off")}</td>
              </tr>
              <tr>
                <th>{t("google.lastRun")}</th>
                <td>{data.lastRunUtc ? formatDateTime(data.lastRunUtc) : t("google.never")}</td>
              </tr>
              {data.lastRunUtc && (
                <tr>
                  <th />
                  <td>
                    <Badge appearance="tint" color="success">
                      {t("google.pushed")}: {data.pushed}
                    </Badge>{" "}
                    <Badge appearance="tint" color="informative">
                      {t("google.unchanged")}: {data.unchanged}
                    </Badge>{" "}
                    <Badge appearance="tint" color="subtle">
                      {t("google.skipped")}: {data.skipped}
                    </Badge>{" "}
                    <Badge appearance="tint" color={data.failed > 0 ? "danger" : "subtle"}>
                      {t("google.failed")}: {data.failed}
                    </Badge>
                  </td>
                </tr>
              )}
            </tbody>
          </table>

          {data.errors.length > 0 && (
            <MessageBar intent="error">
              <MessageBarBody>
                <b>{t("google.errors")}</b>
                <ul style={{ margin: "4px 0 0", paddingLeft: 18 }}>
                  {data.errors.map((e) => (
                    <li key={e}>{e}</li>
                  ))}
                </ul>
              </MessageBarBody>
            </MessageBar>
          )}

          <Caption1 className="muted">{t("google.note")}</Caption1>
          <Caption1 className="muted">{t("google.pushAll.hint")}</Caption1>
          <div>
            <Button appearance="primary" disabled={!me.isOwner || busy} onClick={() => void push(false)}>
              {t("google.push")}
            </Button>{" "}
            <Button disabled={!me.isOwner || busy} onClick={() => void push(true)}>
              {t("google.pushAll")}
            </Button>
            {!me.isOwner && (
              <Caption1 className="muted" style={{ marginLeft: 8 }}>
                {t("google.push.ownerOnly")}
              </Caption1>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
