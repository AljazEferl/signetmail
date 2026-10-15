import { Body1, Button, Caption1, MessageBar, MessageBarBody, Subtitle2 } from "@fluentui/react-components";
import { SearchRegular } from "@fluentui/react-icons";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { PersonPicker, SignatureFrame } from "../components/common";
import { useI18n } from "../i18n";
import { errorText, usePortal } from "../lib/context";
import type { Resolved } from "../lib/types";

/** Kateri podpis dobi posamezna oseba in iz katere organizacije — za preverjanje pravil. */
export function CheckPage() {
  const { t } = useI18n();
  const { api, me } = usePortal();
  const [params] = useSearchParams();
  const [upn, setUpn] = useState(params.get("upn") ?? me.upn);
  const [result, setResult] = useState<Resolved | null>(null);
  const [error, setError] = useState<string | null>(null);

  const check = async (who = upn) => {
    try {
      setResult(await api.resolve(who));
      setError(null);
    } catch (e) {
      setResult(null);
      setError(errorText(e));
    }
  };

  // Iz strani Uporabniki: ?upn=… takoj pokaže rezultat za to osebo.
  useEffect(() => {
    const fromLink = params.get("upn");
    if (fromLink) void check(fromLink);
  }, [params]);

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
          {!result.templateSlug ? (
            <MessageBar intent="warning">
              <MessageBarBody>{t("check.none")}</MessageBarBody>
            </MessageBar>
          ) : (
            <dl className="trace">
              <dt>{t("check.rule")}</dt>
              <dd>
                {result.ruleName ?? t("check.ruleUnnamed")}
                {result.rulePriority != null && <span className="muted"> · {t("check.priority", { n: result.rulePriority })}</span>}
              </dd>
              <dt>{t("check.signature")}</dt>
              <dd>{result.templateName}</dd>
              <dt>{t("check.organization")}</dt>
              <dd>{result.organizationName}</dd>
              <dt>{t("check.campaign")}</dt>
              <dd>{result.campaignName ?? <span className="muted">{t("check.noCampaign")}</span>}</dd>
            </dl>
          )}
          {result.html && (
            <>
              <Body1>
                <b>{t("check.new")}</b>
              </Body1>
              <div className="preview-box">
                <SignatureFrame html={result.html} minHeight={180} />
              </div>
              <Body1>
                <b>{t("check.reply")}</b>
              </Body1>
              {result.replyHtml ? (
                <div className="preview-box">
                  <SignatureFrame html={result.replyHtml} minHeight={120} />
                </div>
              ) : (
                <Caption1 className="muted">{t("check.sameReply")}</Caption1>
              )}
            </>
          )}
        </div>
      )}
    </div>
  );
}
