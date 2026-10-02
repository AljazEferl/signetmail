/**
 * Predloga hrani HTML in CSS v enem nizu (<style> na vrhu). Urejevalnik ju prikaže ločeno: zavihek HTML in zavihek CSS.
 * Strežnik pravila iz <style> ob izdaji podpisa prenese v atribute style (odjemalci blokov <style> ne upoštevajo).
 * Obravnavamo samo <style> brez atributov; blok z atributi (npr. media) ali data-inline="false" ostane v HTML.
 */
const PLAIN_STYLE = /<style>([\s\S]*?)<\/style\s*>/gi;

export interface TemplateParts {
  css: string;
  body: string;
}

export function splitStyle(html: string): TemplateParts {
  const blocks: string[] = [];
  const body = html.replace(PLAIN_STYLE, (_, css: string) => {
    if (css.trim()) blocks.push(css.trim());
    return "";
  });
  return { css: blocks.join("\n\n"), body: body.replace(/^\s+/, "") };
}

export function joinStyle(css: string, body: string): string {
  const trimmed = css.trim();
  return trimmed ? `<style>\n${trimmed}\n</style>\n${body}` : body;
}
