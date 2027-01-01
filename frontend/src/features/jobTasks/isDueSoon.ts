const DUE_SOON_DAYS = 3
const DAY_IN_MS = 24 * 60 * 60 * 1000

/** True for a date ("2026-12-28") that has passed or is at most three calendar days away. */
export function isDueSoon(isoDate: string, now = new Date()): boolean {
  const [year = 0, month = 1, day = 1] = isoDate.split('-').map(Number)
  // Both calendar days are taken as UTC, so a daylight saving change cannot shift the result.
  const dueDay = Date.UTC(year, month - 1, day)
  const today = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())
  return dueDay - today <= DUE_SOON_DAYS * DAY_IN_MS
}
