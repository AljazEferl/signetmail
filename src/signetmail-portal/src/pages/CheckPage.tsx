import { Body1, Button, Caption1, MessageBar, MessageBarBody, Subtitle2 } from "@fluentui/react-components";
import { SearchRegular } from "@fluentui/react-icons";
import { useState } from "react";
import { PersonPicker, SignatureFrame } from "../components/common";
import { useI18n } from "../i18n";
import { errorText, usePortal } from "../lib/context";
import type { Resolved } from "../lib/types";

/** Kateri podpis dobi posamezna oseba in iz katere organizacije — za preverjanje pravil. */
export function CheckPage() {
  const { t } = useI18n();
  const { api, me } = usePortal();
  const [upn, setUpn] = useState(me.upn);
  const [result, setResult] = useState<Resolved | null>(null);
  const [error, setError] = useState<string | null>(null);

  const check = async () => {
    try {
      setResult(await api.resolve(upn));
      setError(null);
    } catch (e) {
      setResult(null);
      setError(errorText(e));
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>{t("check.title")}</h1>
          <Caption1 className="muted">{t("check.subtitle")}</Caption1>
        </div>
      </div>

      <form
        className="row"
        style={{ maxWidth: 640, marginBottom: 20 }}
        onSubmit={(e) => {
          e.preventDefault();
          void check();
        }}
      >
        <div style={{ flex: 1 }}>
          <PersonPicker value={upn} onChange={(value) => setUpn(value)} />
        </div>
        <Button appearance="primary" icon={<SearchRegular />} type="submit" disabled={!upn}>
          {t("check.submit")}
        </Button>
      </form>

      {error && (
        <MessageBar intent="error">
          <MessageBarBody>{error}</MessageBarBody>
        </MessageBar>
      )}

      {result && (
        <div className="stack" style={{ maxWidth: 800 }}>
          <Subtitle2>{result.displayName}</Subtitle2>
          {result.message ? (
            <MessageBar intent="warning">
              <MessageBarBody>{result.message}</MessageBarBody>
            </MessageBar>
          ) : (
            <Body1>
              {t("check.resultPrefix")} <b>{result.templateName}</b> {t("check.resultMiddle")} <b>{result.organizationName}</b>.
            </Body1>
          )}
          {result.html && (
            <div className="preview-box">
              <SignatureFrame html={result.html} minHeight={180} />
            </div>
          )}
        </div>
      )}
    </div>
  );
}
