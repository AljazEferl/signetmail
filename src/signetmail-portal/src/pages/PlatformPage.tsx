import { Badge, Button, Caption1, Field, Input, MessageBar, MessageBarBody, Spinner, Table, TableBody, TableCell, TableHeader, TableHeaderCell, TableRow } from "@fluentui/react-components";
import { useState } from "react";
import { ConfirmDialog } from "../components/common";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import type { PlatformTenant } from "../lib/types";

type Action = { kind: "suspend" | "trial" | "license" | "delete"; tenant: PlatformTenant };

export function PlatformPage() {
  const { t, formatDateTime } = useI18n();
  const { api, me, notify, fail } = usePortal();
  const data = useLoad(() => (me.isPlatformAdmin ? api.platformTenants() : Promise.resolve([] as PlatformTenant[])), [me.isPlatformAdmin]);
  const [action, setAction] = useState<Action | null>(null);
  const [value, setValue] = useState("");

  const run = async (work: () => Promise<void>) => {
    try {
      await work();
      notify(t("platform.toast.done"));
      setAction(null);
      setValue("");
      data.reload();
    } catch (error) {
      fail(error);
    }
  };

  const confirm = () => {
    if (!action) return;
    const id = action.tenant.id;
    if (action.kind === "delete") return run(() => api.deleteTenant(id, value));
    if (action.kind === "suspend") return run(() => api.setTenantStatus(id, "Suspended"));
    if (action.kind === "trial") return run(() => api.extendTenantTrial(id, Number(value)));
    return run(() => api.setTenantLicense(id, value.trim()));
  };

  const open = (kind: Action["kind"], tenant: PlatformTenant) => {
    setValue(kind === "trial" ? "30" : "");
    setAction({ kind, tenant });
  };

  const rows = data.data ?? [];
  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("platform.title")}</h1>
          <Caption1 className="muted">{t("platform.subtitle")}</Caption1>
        </div>
      </div>
      {data.loading && <Spinner />}
      {data.error && (
        <MessageBar intent="error">
          <MessageBarBody>{data.error}</MessageBarBody>
        </MessageBar>
      )}
      {!data.loading && rows.length === 0 && <Caption1 className="muted">{t("platform.empty")}</Caption1>}
      {rows.length > 0 && (
        <Table aria-label={t("platform.title")}>
          <TableHeader>
            <TableRow>
              <TableHeaderCell>{t("platform.col.name")}</TableHeaderCell>
              <TableHeaderCell>{t("platform.col.status")}</TableHeaderCell>
              <TableHeaderCell>{t("platform.col.license")}</TableHeaderCell>
              <TableHeaderCell>{t("platform.col.users")}</TableHeaderCell>
              <TableHeaderCell>{t("platform.col.created")}</TableHeaderCell>
              <TableHeaderCell>{t("platform.col.actions")}</TableHeaderCell>
            </TableRow>
          </TableHeader>
          <TableBody>
            {rows.map((row) => (
              <TableRow key={row.id}>
                <TableCell>
                  <b>{row.name}</b> {row.isDefault && <Badge appearance="outline">{t("platform.own")}</Badge>}
                  <Caption1 className="muted" style={{ display: "block" }}>
                    {row.primaryDomain ?? row.entraTenantId}
                  </Caption1>
                  {!row.isDefault && !row.consentedUtc && (
                    <Caption1 style={{ display: "block", color: "var(--colorPaletteDarkOrangeForeground1)" }}>{t("platform.consent.no")}</Caption1>
                  )}
                </TableCell>
                <TableCell>
                  <Badge color={row.status === "Active" ? "success" : row.status === "Pending" ? "warning" : "danger"}>{t(`platform.status.${row.status}` as never)}</Badge>
                </TableCell>
                <TableCell>
                  {t(`license.kind.${row.license.kind}` as never)} · {t(`license.state.${row.license.state}` as never)}
                  <Caption1 className="muted" style={{ display: "block" }}>
                    {row.license.daysLeft !== null ? t("license.daysLeft", { days: row.license.daysLeft }) : t("license.never")}
                  </Caption1>
                </TableCell>
                <TableCell>
                  {t("platform.active", { used: row.license.activeUsers, max: row.license.maxUsers || "∞" })}
                  <Caption1 className="muted" style={{ display: "block" }}>
                    {t("platform.directory", { count: row.directoryUsers })}
                  </Caption1>
                </TableCell>
                <TableCell>{formatDateTime(row.createdUtc)}</TableCell>
                <TableCell>
                  <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
                    <Button size="small" onClick={() => open("trial", row)}>
                      {t("platform.trial")}
                    </Button>
                    <Button size="small" onClick={() => open("license", row)}>
                      {t("platform.license")}
                    </Button>
                    {!row.isDefault &&
                      (row.status === "Active" ? (
                        <Button size="small" appearance="subtle" onClick={() => open("suspend", row)}>
                          {t("platform.suspend")}
                        </Button>
                      ) : (
                        <Button size="small" appearance="primary" onClick={() => void run(() => api.setTenantStatus(row.id, "Active"))}>
                          {t(row.status === "Pending" ? "platform.approve" : "platform.resume")}
                        </Button>
                      ))}
                    {!row.isDefault && row.status !== "Active" && (
                      <Button size="small" appearance="subtle" onClick={() => open("delete", row)}>
                        {t("platform.delete")}
                      </Button>
                    )}
                  </div>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}

      <ConfirmDialog
        open={action !== null}
        title={
          action?.kind === "suspend"
            ? t("platform.suspend.title", { name: action.tenant.name })
            : action?.kind === "delete"
              ? t("platform.delete.title", { name: action.tenant.name })
              : action?.kind === "trial"
              ? t("platform.trial.title", { name: action.tenant.name })
              : t("platform.license.title", { name: action?.tenant.name ?? "" })
        }
        confirmLabel={action?.kind === "suspend" ? t("platform.suspend") : action?.kind === "delete" ? t("platform.delete") : t("platform.save")}
        danger={action?.kind === "suspend" || action?.kind === "delete"}
        onConfirm={() => void confirm()}
        onCancel={() => setAction(null)}
      >
        {action?.kind === "suspend" ? (
          t("platform.suspend.body")
        ) : action?.kind === "delete" ? (
          <>
            <p>{t("platform.delete.body")}</p>
            <Field label={action.tenant.name}>
              <Input value={value} onChange={(_, d) => setValue(d.value)} />
            </Field>
          </>
        ) : (
          <Field label={action?.kind === "trial" ? t("platform.trial.days") : t("platform.license.key")}>
            <Input value={value} onChange={(_, d) => setValue(d.value)} type={action?.kind === "trial" ? "number" : "text"} />
          </Field>
        )}
      </ConfirmDialog>
    </div>
  );
}
