/**
 * Money as text (spec 0004, Req 1 and 13): the Turkish spelling the user types and reads ↔ the API's "1250.50".
 * Text only, no arithmetic: a JavaScript number never holds money (docs/conventions.md, Data rules).
 */
const PLAIN = /^(\d+)(?:,(\d{1,2}))?$/;
const GROUPED = /^([1-9]\d{0,2}(?:\.\d{3})+)(?:,(\d{1,2}))?$/;

/** "1.250.000,5" → "1250000.5"; null when it is not a Turkish amount ("1250.50" is refused, never guessed). */
export function toApiAmount(text: string): string | null {
  const parts = PLAIN.exec(text.trim()) ?? GROUPED.exec(text.trim());
  if (!parts) return null;
  const lira = parts[1]!.replaceAll('.', '');
  return parts[2] ? `${lira}.${parts[2]}` : lira;
}

/** "395000.50" → "395.000,50", "395000.00" → "395.000": what an input is filled with. */
export function toTypedAmount(apiAmount: string): string {
  const [lira = '', kurus = ''] = apiAmount.split('.');
  const grouped = lira.replace(/\B(?=(\d{3})+$)/g, '.');
  return /^0*$/.test(kurus) ? grouped : `${grouped},${kurus.padEnd(2, '0')}`;
}

export const formatAmount = (apiAmount: string): string => `₺${toTypedAmount(apiAmount)}`;

/** "2026-12-31" → "31.12.2026". */
export const formatDay = (isoDay: string): string => isoDay.split('-').reverse().join('.');
