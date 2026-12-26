/**
 * Pure helpers for the site request screens. Kept free of React so they can be
 * unit tested directly.
 */
import type { SiteRequest, SiteRequestLine, SiteRequestStatus } from "./api";

/** Statuses where the requester may still edit or submit. */
export const REQUESTER_EDITABLE_STATUSES: readonly SiteRequestStatus[] = ["draft", "returned"];

/** Statuses where the requester may cancel. Mirrors `SiteRequest.Cancel`. */
export const REQUESTER_CANCELLABLE_STATUSES: readonly SiteRequestStatus[] = [
  "draft",
  "submitted",
  "returned",
];

/** Only a submitted request can be decided on. Mirrors `SiteRequest.Confirm/Return/Reject`. */
export const DECIDABLE_STATUSES: readonly SiteRequestStatus[] = ["submitted"];

export function canSubmit(request: Pick<SiteRequest, "status">): boolean {
  return REQUESTER_EDITABLE_STATUSES.includes(request.status as SiteRequestStatus);
}

export function canCancel(request: Pick<SiteRequest, "status">): boolean {
  return REQUESTER_CANCELLABLE_STATUSES.includes(request.status as SiteRequestStatus);
}

export function canDecide(request: Pick<SiteRequest, "status">): boolean {
  return DECIDABLE_STATUSES.includes(request.status as SiteRequestStatus);
}

export function canComplete(request: Pick<SiteRequest, "status">): boolean {
  return request.status === "confirmed";
}

/** ETag header value for the row version, matching `ETagHelper.ToETag` on the backend. */
export function etagFor(rowVersion: number): string {
  return `"${rowVersion}"`;
}

export function lineTotal(
  line: Pick<SiteRequestLine, "quantity" | "estimatedUnitPrice">,
): number | null {
  if (line.estimatedUnitPrice == null) {
    return null;
  }
  return line.quantity * line.estimatedUnitPrice;
}

/**
 * Sum of line totals. Returns null when no line exposes pricing, so the UI can say
 * "not available" instead of showing a misleading zero.
 */
export function requestTotal(lines: readonly SiteRequestLine[]): number | null {
  let total = 0;
  let priced = 0;
  for (const line of lines) {
    const value = lineTotal(line);
    if (value == null) {
      continue;
    }
    total += value;
    priced += 1;
  }
  return priced === 0 ? null : total;
}

/** True when at least one line is missing pricing, so a total would be partial. */
export function hasUnpricedLines(lines: readonly SiteRequestLine[]): boolean {
  return lines.some((line) => line.estimatedUnitPrice == null);
}

export function countByStatus(requests: readonly SiteRequest[]): Record<string, number> {
  const counts: Record<string, number> = {};
  for (const request of requests) {
    counts[request.status] = (counts[request.status] ?? 0) + 1;
  }
  return counts;
}

/** ISO date (yyyy-mm-dd) for a Date, in local time — the shape the API expects for DateOnly. */
export function toDateOnly(value: Date): string {
  const year = value.getFullYear();
  const month = String(value.getMonth() + 1).padStart(2, "0");
  const day = String(value.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

/** Today at local midnight, for the "needed by" minimum. */
export function todayDateOnly(now: Date = new Date()): string {
  return toDateOnly(now);
}
