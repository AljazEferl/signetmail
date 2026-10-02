import { splitStyle } from "./templateParts";

export type LintLevel = "warning" | "info";

export interface LintIssue {
  code:
    | "script"
    | "unsupportedTag"
    | "eventHandler"
    | "layoutCss"
    | "externalCss"
    | "imageAlt"
    | "imageSize"
    | "imageHttp"
    | "imageData"
    | "imageRelative"
    | "residualCss"
    | "large"
    | "roundCorners";
  level: LintLevel;
  count?: number;
}

const count = (text: string, pattern: RegExp) => (text.match(pattern) ?? []).length;

/** Hitra preverba predloge za težave, ki jih povzročajo e-poštni odjemalci (predvsem Outlook). Brez strežnika. */
export function lintSignature(template: string): LintIssue[] {
  const { css, body } = splitStyle(template);
  const all = `${template}`;
  const issues: LintIssue[] = [];
  const add = (code: LintIssue["code"], level: LintLevel, n?: number) => issues.push({ code, level, count: n });

  if (/<script\b/i.test(all)) add("script", "warning");
  const tags = count(all, /<(iframe|object|embed|form|video|audio|canvas|svg)\b/gi);
  if (tags) add("unsupportedTag", "warning", tags);
  const handlers = count(all, /\son[a-z]+\s*=/gi);
  if (handlers) add("eventHandler", "warning", handlers);

  const layout = count(all, /(display\s*:\s*(flex|grid)|position\s*:\s*(absolute|fixed|sticky)|float\s*:\s*(left|right)|var\(--|calc\()/gi);
  if (layout) add("layoutCss", "warning", layout);
  if (/<link\b[^>]*stylesheet/i.test(all) || /@import\b/i.test(all) || /@font-face\b/i.test(all)) add("externalCss", "warning");

  const images = all.match(/<img\b[^>]*>/gi) ?? [];
  const noAlt = images.filter((img) => !/\salt\s*=/i.test(img)).length;
  if (noAlt) add("imageAlt", "info", noAlt);
  const noSize = images.filter((img) => !/\swidth\s*=/i.test(img) && !/width\s*:/i.test(img)).length;
  if (noSize) add("imageSize", "info", noSize);
  const http = images.filter((img) => /\ssrc\s*=\s*["']?http:\/\//i.test(img)).length;
  if (http) add("imageHttp", "warning", http);
  const data = images.filter((img) => /\ssrc\s*=\s*["']?data:/i.test(img)).length;
  if (data) add("imageData", "warning", data);
  const relative = images.filter((img) => /\ssrc\s*=\s*["']?(\/(?!\/)|\.\.?\/)/i.test(img)).length;
  if (relative) add("imageRelative", "warning", relative);

  const residual = count(`${css}\n${body}`, /(:hover|:focus|@media)/gi);
  if (residual) add("residualCss", "info", residual);
  if (/border-radius\s*:/i.test(all)) add("roundCorners", "info");
  if (all.length > 60_000) add("large", "warning");
  return issues;
}
