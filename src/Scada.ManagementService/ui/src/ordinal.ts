/** Compares two names by UTF-16 code units, as an ordinal comparison does. */
// SDS-UI-15 — Ordinal name comparison
export function compareOrdinal(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0;
}
