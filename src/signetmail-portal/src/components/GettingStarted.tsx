import { Button, Caption1, Subtitle2 } from "@fluentui/react-components";
import { CheckmarkCircleFilled, CircleRegular, DismissRegular } from "@fluentui/react-icons";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useI18n } from "../i18n";
import { useLoad, usePortal } from "../lib/context";
import type { MessageKey } from "../i18n";

const hiddenKey = "signetmail.gettingStarted.hidden";

function readHidden(): boolean {
  try {
    return window.localStorage.getItem(hiddenKey) === "1";
  } catch {
    return false;
  }
}

/** Prvi koraki za novo namestitev: kaj je že narejeno in kaj še manjka. Izgine, ko je vse narejeno, ali ko ga uporabnik skrije. */
export function GettingStarted() {
  const { t } = useI18n();
  const { api } = usePortal();
  const navigate = useNavigate();
  const [hidden, setHidden] = useState(readHidden);
  const overview = useLoad(() => (hidden ? Promise.resolve(null) : api.overview()), [hidden]);
  const o = overview.data;
  if (hidden || !o) return null;

  const steps: { key: string; done: boolean; title: MessageKey; body: MessageKey; to?: string; href?: string; action: MessageKey }[] = [
    { key: "directory", done: o.directoryUsers > 0, title: "start.directory", body: "start.directory.body", href: "/docs/entra-setup.html", action: "start.directory.action" },
    { key: "signature", done: o.publishedSignatures > 0, title: "start.signature", body: "start.signature.body", href: "/docs/signatures.html", action: "start.signature.action" },
    { key: "rules", done: o.rules > 0, title: "start.rules", body: "start.rules.body", to: "/rules", action: "start.rules.action" },
    { key: "check", done: o.usersWithSignature > 0, title: "start.check", body: "start.check.body", to: "/check", action: "start.check.action" },
    { key: "delivery", done: o.activeAny > 0, title: "start.delivery", body: "start.delivery.body", href: "/docs/delivery.html", action: "start.delivery.action" },
  ];
  const done = steps.filter((s) => s.done).length;
  if (done === steps.length) return null;
  const next = steps.find((s) => !s.done);

  const hide = () => {
    try {
      window.localStorage.setItem(hiddenKey, "1");
    } catch {
      /* brez shrambe se skrije samo do osvežitve */
    }
    setHidden(true);
  };

  return (
    <section className="panel panel-pad getting-started" aria-labelledby="gs-title">
      <div className="row" style={{ justifyContent: "space-between", alignItems: "flex-start" }}>
        <div>
          <Subtitle2 id="gs-title">{t("start.title")}</Subtitle2>
          <Caption1 className="muted" style={{ display: "block" }}>
            {t("start.progress", { done, total: steps.length })}
          </Caption1>
        </div>
        <Button appearance="subtle" icon={<DismissRegular />} onClick={hide} aria-label={t("start.hide")} title={t("start.hide")} />
      </div>
      <ol className="gs-steps">
        {steps.map((s) => (
          <li key={s.key} className={s.done ? "done" : s === next ? "next" : ""}>
            {s.done ? <CheckmarkCircleFilled className="gs-icon ok" /> : <CircleRegular className="gs-icon" />}
            <div>
              <div className="gs-title">{t(s.title)}</div>
              {!s.done && <Caption1 className="muted">{t(s.body)}</Caption1>}
              {s === next && (
                <div style={{ marginTop: 6 }}>
                  {s.to ? (
                    <Button size="small" appearance="primary" onClick={() => navigate(s.to!)}>
                      {t(s.action)}
                    </Button>
                  ) : (
                    <Button size="small" appearance="primary" as="a" href={s.href} target="_blank" rel="noreferrer">
                      {t(s.action)}
                    </Button>
                  )}
                </div>
              )}
            </div>
          </li>
        ))}
      </ol>
    </section>
  );
}
