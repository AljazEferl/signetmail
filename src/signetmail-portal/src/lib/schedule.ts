/**
 * Časovno okno pravila (akcija). API hrani UTC; polje datetime-local v brskalniku pa dela z lokalnim časom
 * brez pasu ("2026-10-05T08:00"), zato pretvarjamo v obe smeri.
 */

const pad = (n: number) => String(n).padStart(2, "0");

/** ISO (UTC) → vrednost za <input type="datetime-local"> v lokalnem času; neveljavno/prazno → "". */
export function toLocalInput(iso: string | null | undefined): string {
  if (!iso) return "";
  const date = new Date(/(Z|[+-]\d\d:?\d\d)$/.test(iso) ? iso : `${iso}Z`);
  if (Number.isNaN(date.getTime())) return "";
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/** Vrednost iz <input type="datetime-local"> (lokalni čas) → ISO v UTC; prazno/neveljavno → null. */
export function fromLocalInput(value: string): string | null {
  if (!value) return null;
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}
