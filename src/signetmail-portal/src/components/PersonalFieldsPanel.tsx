import { Button, Caption1, Input, Subtitle2 } from "@fluentui/react-components";
import { AddRegular, DeleteRegular, SaveRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useI18n } from "../i18n";
import { usePortal } from "../lib/context";
import type { PersonalFieldDefinition } from "../lib/types";

/** Lastnik določi polja, ki jih uporabniki izpolnijo sami v add-inu (v predlogi user.my.<ključ>). */
export function PersonalFieldsPanel() {
  const { api, notify, fail } = usePortal();
  const { t } = useI18n();
  const [rows, setRows] = useState<PersonalFieldDefinition[]>([]);

  useEffect(() => {
    api
      .personalFields()
      .then(setRows)
      .catch(() => setRows([]));
  }, [api]);

  const update = (index: number, patch: Partial<PersonalFieldDefinition>) =>
    setRows((current) => current.map((r, i) => (i === index ? { ...r, ...patch } : r)));

  const save = async () => {
    try {
      await api.savePersonalFields(rows.filter((r) => r.key.trim() || r.label.trim()));
      notify(t("personal.saved"));
    } catch (error) {
      fail(error);
    }
  };

  return (
    <div className="panel stack" style={{ padding: 16, marginTop: 20 }}>
      <Subtitle2>{t("personal.title")}</Subtitle2>
      <Caption1 className="muted">{t("personal.hint")}</Caption1>
      {rows.map((row, i) => (
        <div key={i} className="row" style={{ gap: 8, alignItems: "center" }}>
          <Input value={row.label} placeholder={t("personal.label")} onChange={(_, d) => update(i, { label: d.value })} style={{ flex: 1 }} />
          <Input
            value={row.key}
            placeholder="linkedin"
            onChange={(_, d) => update(i, { key: d.value.replace(/[^a-zA-Z0-9]/g, "") })}
            style={{ width: 160 }}
            aria-label={t("personal.key")}
          />
          <Caption1 className="muted" style={{ width: 170 }}>{`{{ user.my.${row.key || "…"} }}`}</Caption1>
          <Button appearance="subtle" icon={<DeleteRegular />} aria-label={t("personal.remove")} onClick={() => setRows(rows.filter((_, j) => j !== i))} />
        </div>
      ))}
      <div className="row" style={{ gap: 8 }}>
        <Button icon={<AddRegular />} disabled={rows.length >= 10} onClick={() => setRows([...rows, { key: "", label: "" }])}>
          {t("personal.add")}
        </Button>
        <Button appearance="primary" icon={<SaveRegular />} onClick={() => void save()}>
          {t("personal.save")}
        </Button>
      </div>
    </div>
  );
}
