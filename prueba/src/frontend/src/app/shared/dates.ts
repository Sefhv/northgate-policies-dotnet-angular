/** Northgate's operating timezone (foundation Assumptions). */
export const LONDON_TZ = 'Europe/London';

const dateParts = new Intl.DateTimeFormat('en-CA', {
  timeZone: LONDON_TZ,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
});

const timestampFormat = new Intl.DateTimeFormat('en-GB', {
  timeZone: LONDON_TZ,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  timeZoneName: 'short',
});

/** Today as YYYY-MM-DD in Europe/London. The API stays authoritative. */
export function todayInLondon(now: Date = new Date()): string {
  const parts = dateParts.formatToParts(now);
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? '';
  return `${get('year')}-${get('month')}-${get('day')}`;
}

/** UTC ISO timestamp shown in Europe/London local time. */
export function formatLondonTimestamp(isoUtc: string | null | undefined): string {
  if (!isoUtc) return '';
  const date = new Date(isoUtc);
  return Number.isNaN(date.getTime()) ? isoUtc : timestampFormat.format(date);
}
