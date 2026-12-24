/** Time in the browser's locale and zone. */
// SDS-VIEW-25 — Local time of an ISO string
export function formatLocalTime(iso: string): string {
  return new Date(iso).toLocaleString();
}
