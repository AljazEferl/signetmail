import { Badge, Button, Caption1, Checkbox, Field, Input, MessageBar, MessageBarBody, Select, Spinner } from "@fluentui/react-components";
import { useState } from "react";
import { ConfirmDialog } from "../components/common";
import { ProNotice, useProFeatures } from "../components/ProGate";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import type { ApiTokenInfo, CreatedToken } from "../lib/types";

const codeStyle = {
  margin: "4px 0 0",
  padding: "8px 10px",
  background: "var(--colorNeutralBackground3)",
  borderRadius: 4,
  fontSize: 12,
  overflowX: "auto",
  whiteSpace: "pre-wrap",
  wordBreak: "break-all",
} as const;

export function ConnectionsPage() {
  const { pro, license } = useProFeatures();
  const { t, formatDateTime } = useI18n();
  const { api, me, notify, fail } = usePortal();
  const data = useLoad(() => (me.isOwner ? api.connections() : Promise.resolve(undefined)), [me.isOwner]);
  const [name, setName] = useState("");
  const [days, setDays] = useState("90");
  const [canWrite, setCanWrite] = useState(false);
  const [busy, setBusy] = useState(false);
  const [created, setCreated] = useState<CreatedToken | null>(null);
  const [revoking, setRevoking] = useState<ApiTokenInfo | null>(null);

  const copy = (text: string) => {
    navigator.clipboard
      .writeText(text)
      .then(() => notify(t("connections.copied")))
      .catch(fail);
  };

  const create = async () => {
    setBusy(true);
    try {
      const result = await api.createToken(name.trim(), days === "never" ? null : Number(days), canWrite);
      setCreated(result);
      setName("");
      notify(t("connections.toast.created"));
      data.reload();
    } catch (error) {
      fail(error);
    } finally {
      setBusy(false);
    }
  };

  const statusOf = (token: ApiTokenInfo) =>
    token.revokedUtc
      ? { label: t("connections.status.revoked"), color: "danger" as const }
      : token.expiresUtc && new Date(token.expiresUtc).getTime() <= Date.now()
        ? { label: t("connections.status.expired"), color: "warning" as const }
        : { label: t("connections.status.active"), color: "success" as const };

  const info = data.data;
  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("connections.title")}</h1>
          <Caption1 className="muted">{t("connections.subtitle")}</Caption1>
        </div>
      </div>

      {!me.isOwner && (
        <MessageBar intent="info">
          <MessageBarBody>{t("connections.ownerOnly")}</MessageBarBody>
        </MessageBar>
      )}
      {data.loading && <Spinner />}
      {data.error && (
        <MessageBar intent="error">
          <MessageBarBody>{data.error}</MessageBarBody>
        </MessageBar>
      )}

      {info && !info.enabled && (
        <MessageBar intent="warning">
          <MessageBarBody>{t("connections.disabled")}</MessageBarBody>
        </MessageBar>
      )}

      {info && info.enabled && (
        <>
          <div className="panel stack" style={{ padding: 16 }}>
            <div>
              <b>{t("connections.endpoint")}</b>
              <pre style={codeStyle}>{info.endpoint}</pre>
            </div>
            <div>
              <b>{t("connections.what")}</b>
              <Caption1 className="muted" style={{ display: "block" }}>
                {t("connections.what.body")}
              </Caption1>
            </div>
          </div>

          {!pro && <ProNotice license={license} />}
          <div className="panel stack" style={{ padding: 16, ...(pro ? {} : { opacity: 0.5, pointerEvents: "none" }) }} aria-disabled={!pro}>
            <b>{t("connections.create.title")}</b>
            <div style={{ display: "flex", gap: 12, alignItems: "flex-end", flexWrap: "wrap" }}>
              <Field label={t("connections.create.name")} style={{ minWidth: 260 }}>
                <Input
                  value={name}
                  maxLength={100}
                  placeholder={t("connections.create.namePlaceholder")}
                  onChange={(_, d) => setName(d.value)}
                />
              </Field>
              <Field label={t("connections.create.expiry")}>
                <Select value={days} onChange={(_, d) => setDays(d.value)}>
                  <option value="30">{t("connections.expiry.30")}</option>
                  <option value="90">{t("connections.expiry.90")}</option>
                  <option value="365">{t("connections.expiry.365")}</option>
                  <option value="never">{t("connections.expiry.never")}</option>
                </Select>
              </Field>
              <Button appearance="primary" disabled={busy || name.trim().length === 0} onClick={() => void create()}>
                {t("connections.create.button")}
              </Button>
            </div>
            <Checkbox
              checked={canWrite}
              onChange={(_, d) => setCanWrite(d.checked === true)}
              label={t("connections.create.canWrite")}
            />
            <Caption1 className="muted">{t("connections.create.canWrite.hint")}</Caption1>
          </div>

          {created && (
            <div className="panel stack" style={{ padding: 16 }}>
              <MessageBar intent="warning">
                <MessageBarBody>
                  <b>{t("connections.created.title")}</b>
                  <br />
                  {t("connections.created.warning")}
                </MessageBarBody>
              </MessageBar>
              <Snippet label={t("connections.created.token")} text={created.secret} copyLabel={t("connections.copy")} onCopy={copy} />
              <Snippet
                label={t("connections.created.claudeCode")}
                text={`claude mcp add --transport http signetmail ${created.endpoint} --header "Authorization: Bearer ${created.secret}"`}
                copyLabel={t("connections.copy")}
                onCopy={copy}
              />
              <Snippet
                label={t("connections.created.desktop")}
                text={JSON.stringify(
                  { mcpServers: { signetmail: { type: "http", url: created.endpoint, headers: { Authorization: `Bearer ${created.secret}` } } } },
                  null,
                  2,
                )}
                copyLabel={t("connections.copy")}
                onCopy={copy}
              />
              <Snippet
                label={t("connections.created.web")}
                text={created.urlWithToken}
                hint={t("connections.created.webHint")}
                copyLabel={t("connections.copy")}
                onCopy={copy}
              />
              <div>
                <Button onClick={() => setCreated(null)}>{t("connections.created.done")}</Button>
              </div>
            </div>
          )}

          <div className="panel stack" style={{ padding: 16 }}>
            <b>{t("connections.tokens.title")}</b>
            {info.tokens.length === 0 ? (
              <Caption1 className="muted">{t("connections.tokens.empty")}</Caption1>
            ) : (
              <table className="simple">
                <thead>
                  <tr>
                    <th>{t("connections.col.name")}</th>
                    <th>{t("connections.col.access")}</th>
                    <th>{t("connections.col.token")}</th>
                    <th>{t("connections.col.created")}</th>
                    <th>{t("connections.col.lastUsed")}</th>
                    <th>{t("connections.col.expires")}</th>
                    <th>{t("connections.col.status")}</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {info.tokens.map((token) => {
                    const status = statusOf(token);
                    return (
                      <tr key={token.id}>
                        <td>
                          {token.name}
                          <br />
                          <Caption1 className="muted">{token.createdBy}</Caption1>
                        </td>
                        <td>
                          <Badge appearance="outline" color={token.canWrite ? "brand" : "subtle"}>
                            {token.canWrite ? t("connections.access.write") : t("connections.access.read")}
                          </Badge>
                        </td>
                        <td>
                          <code>{token.prefix}…</code>
                        </td>
                        <td>{formatDateTime(token.createdUtc)}</td>
                        <td>{token.lastUsedUtc ? formatDateTime(token.lastUsedUtc) : t("connections.neverUsed")}</td>
                        <td>{token.expiresUtc ? formatDateTime(token.expiresUtc) : t("connections.never")}</td>
                        <td>
                          <Badge appearance="tint" color={status.color}>
                            {status.label}
                          </Badge>
                        </td>
                        <td>
                          {!token.revokedUtc && (
                            <Button size="small" onClick={() => setRevoking(token)}>
                              {t("connections.revoke")}
                            </Button>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            )}
          </div>
        </>
      )}

      <ConfirmDialog
        open={revoking !== null}
        title={t("connections.revokeTitle")}
        danger
        confirmLabel={t("connections.revoke")}
        onCancel={() => setRevoking(null)}
        onConfirm={() => {
          const token = revoking!;
          setRevoking(null);
          api
            .revokeToken(token.id)
            .then(() => {
              notify(t("connections.toast.revoked"));
              data.reload();
            })
            .catch(fail);
        }}
      >
        {revoking && t("connections.revokeBody", { name: revoking.name })}
      </ConfirmDialog>
    </div>
  );
}

function Snippet({
  label,
  text,
  hint,
  copyLabel,
  onCopy,
}: {
  label: string;
  text: string;
  hint?: string;
  copyLabel: string;
  onCopy: (text: string) => void;
}) {
  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
        <b>{label}</b>
        <Button size="small" onClick={() => onCopy(text)}>
          {copyLabel}
        </Button>
      </div>
      <pre style={codeStyle}>{text}</pre>
      {hint && <Caption1 className="muted">{hint}</Caption1>}
    </div>
  );
}
