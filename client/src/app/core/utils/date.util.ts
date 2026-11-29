/**
 * Formats a Date as a date-only `YYYY-MM-DD` string using LOCAL date parts.
 * The API expects date-only values for joiningDate / startDate / endDate, so we must never
 * send a full ISO timestamp (which would shift the day across timezones).
 */
export function toDateOnly(value: Date | string | null | undefined): string {
  if (value === null || value === undefined || value === '') {
    return '';
  }
  if (typeof value === 'string') {
    // Already date-only or an ISO timestamp: keep the calendar part.
    return value.length >= 10 ? value.substring(0, 10) : value;
  }
  const y = value.getFullYear();
  const m = String(value.getMonth() + 1).padStart(2, '0');
  const d = String(value.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

/** Parses a `YYYY-MM-DD` string into a local Date (midnight). */
export function parseDateOnly(value: string | null | undefined): Date | null {
  if (!value) {
    return null;
  }
  const [y, m, d] = value.substring(0, 10).split('-').map(Number);
  if (!y || !m || !d) {
    return null;
  }
  return new Date(y, m - 1, d);
}

/** Inclusive number of calendar days between two date-only values. */
export function inclusiveDays(start: Date | null, end: Date | null): number {
  if (!start || !end) {
    return 0;
  }
  const ms = Date.UTC(end.getFullYear(), end.getMonth(), end.getDate()) -
    Date.UTC(start.getFullYear(), start.getMonth(), start.getDate());
  return Math.floor(ms / 86_400_000) + 1;
}
