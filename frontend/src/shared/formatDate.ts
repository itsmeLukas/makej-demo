/**
 * Formats a date without time ("2026-12-28") as "28. 12. 2026". It does not go through Date,
 * which would read the value as UTC midnight and could shift the day.
 */
export function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.split('-').map(Number)
  return `${day}. ${month}. ${year}`
}
