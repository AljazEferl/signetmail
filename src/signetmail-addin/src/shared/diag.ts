/**
 * Diagnostika samodejnega zagona (predvsem Outlook na telefonu, kjer ni konzole): kratko sporočilo o poteku
 * se pošlje strežniku, ki ga zapiše v dnevnik (AddinDiag). Brez e-pošte in vsebine sporočila.
 */
export async function diag(apiBaseUrl: string, event: string): Promise<void> {
  try {
    if (!apiBaseUrl || apiBaseUrl.startsWith("__")) return;
    const info = typeof Office !== "undefined" ? Office.context?.diagnostics : undefined;
    const base = apiBaseUrl.endsWith("/") ? apiBaseUrl : `${apiBaseUrl}/`;
    const query = new URLSearchParams({
      e: event.slice(0, 300),
      p: String(info?.platform ?? "?"),
      v: String(info?.version ?? "?"),
      h: String(info?.host ?? "?"),
    });
    const timeout = new Promise<void>((resolve) => setTimeout(resolve, 1500));
    await Promise.race([fetch(`${base}addin/diag?${query.toString()}`, { method: "GET", mode: "no-cors", cache: "no-store" }).then(() => undefined), timeout]);
  } catch {
    // Diagnostika ne sme nikoli ovirati vstavljanja podpisa.
  }
}

export function describeError(error: unknown): string {
  return error instanceof Error ? `${error.name}: ${error.message}` : String(error);
}
