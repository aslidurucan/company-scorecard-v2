/** Months as the API writes them ("2026-12") and as the user reads them ("Aralık 2026"). */
const NAMES = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];

export function formatMonth(period: string): string {
  const [year, month] = period.split('-');
  return `${NAMES[Number(month) - 1]} ${year}`;
}

/** "2026-Q4" → "2026 4. çeyrek". */
export const formatQuarter = (quarter: string): string => quarter.replace(/^(\d+)-Q(\d)$/, '$1 $2. çeyrek');

export function addMonths(period: string, months: number): string {
  const [year = 0, month = 1] = period.split('-').map(Number);
  const index = year * 12 + month - 1 + months;
  return `${String(Math.floor(index / 12)).padStart(4, '0')}-${String((index % 12) + 1).padStart(2, '0')}`;
}

export const monthsFrom = (first: string, count: number): string[] => Array.from({ length: count }, (_, i) => addMonths(first, i));

/** The month to offer first, in the organization's calendar. Only an offer: the server decides by its own clock (Req 10). */
export function thisMonth(now: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat('en-US', { timeZone: 'Europe/Istanbul', year: 'numeric', month: '2-digit' }).formatToParts(now);
  const part = (type: string) => parts.find((item) => item.type === type)?.value ?? '';
  return `${part('year')}-${part('month')}`;
}
