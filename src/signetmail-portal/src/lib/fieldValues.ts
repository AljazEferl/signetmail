import { useEffect, useState } from "react";
import type { PortalApi as Api } from "./api";

const OPEN = "⟦";
const CLOSE = "⟧";
const END = `${OPEN}/${CLOSE}`;

/**
 * Izračuna vrednosti izrazov Liquid ({{ … }}) za izbranega uporabnika s strežniškim predogledom:
 * v besedilni del predloge zapiše oznake z izrazi in prebere rezultat. Tako so vrednosti točno take kot v podpisu.
 * `prelude` so ukazi {% assign %}, od katerih izrazi lahko odvisijo.
 */
export async function evaluateExpressions(
  api: Api,
  templateId: string,
  expressions: string[],
  options: { upn?: string | null; organizationId?: string | null; prelude?: string },
): Promise<Record<string, string>> {
  const unique = [...new Set(expressions)];
  if (!unique.length) return {};
  const text = (options.prelude ?? "") + unique.map((e, i) => `${OPEN}${i}${CLOSE}{{ ${e} }}${END}`).join("");
  const preview = await api.preview(templateId, {
    upn: options.upn || null,
    kind: "New",
    organizationId: options.organizationId || null,
    content: { newHtml: "<p>.</p>", newText: text, replyHtml: null, replyText: null },
  });
  const values: Record<string, string> = {};
  const pattern = new RegExp(`${OPEN}(\\d+)${CLOSE}([\\s\\S]*?)${OPEN}/${CLOSE}`, "g");
  for (const match of preview.text.matchAll(pattern)) values[unique[Number(match[1])]] = match[2];
  return values;
}

/** Izraz iz {{ … }} brez oklepajev in presledkov. */
export function expressionOf(tag: string): string {
  return tag.replace(/^\{\{-?\s*|\s*-?\}\}$/g, "");
}

/** Vsi {% assign %} ukazi predloge (za izraze, ki uporabljajo pomožne spremenljivke). */
export function assignsOf(template: string): string {
  return (template.match(/\{%-?\s*assign\b[\s\S]*?-?%\}/g) ?? []).join("");
}

/** Vrednosti izrazov z zamikom (ne ob vsakem pritisku tipke); ob napaki ostane prazno. */
export function useExpressionValues(
  api: Api,
  templateId: string | undefined,
  expressions: string[],
  options: { upn?: string | null; organizationId?: string | null; prelude?: string },
  enabled = true,
): Record<string, string> {
  const [values, setValues] = useState<Record<string, string>>({});
  const key = JSON.stringify([templateId, [...new Set(expressions)].sort(), options.upn, options.organizationId, options.prelude, enabled]);
  useEffect(() => {
    if (!enabled || !templateId || !expressions.length) return;
    let cancelled = false;
    const handle = window.setTimeout(() => {
      evaluateExpressions(api, templateId, expressions, options)
        .then((result) => !cancelled && setValues(result))
        .catch(() => undefined);
    }, 500);
    return () => {
      cancelled = true;
      window.clearTimeout(handle);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [api, key]);
  return values;
}
