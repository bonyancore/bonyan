export const BUDGET_K = 48_000;
export const LEAK_START_DAY = 30;
export const CONNECT_ALERT_DAY = 36;
export const TODAY_FOUND_DAY = 66;
export const LEAK_RATE_K_PER_DAY = 120;
export const REPORTING_LAG_DAYS = 21;
export const PROJECT_DAYS = 90;
export const DELIVERY_DAYS = [5, 24, 45, 70] as const;

export type Decision = "approve" | "keep" | null;

export interface WorkPackage {
  id: number;
  budgetK: number;
}

export const WORK_PACKAGES: readonly WorkPackage[] = [
  { id: 0, budgetK: 3200 },
  { id: 1, budgetK: 6400 },
  { id: 2, budgetK: 11200 },
  { id: 3, budgetK: 4800 },
  { id: 4, budgetK: 8000 },
  { id: 5, budgetK: 6400 },
  { id: 6, budgetK: 5600 },
  { id: 7, budgetK: 2400 },
];

export type EventKind = "normal" | "alert" | "review";

export interface SiteEvent {
  day: number;
  code: string;
  kind: EventKind;
}

export const SITE_EVENTS: readonly SiteEvent[] = [
  { day: 3, code: "REQ-0412", kind: "normal" },
  { day: 5, code: "PO-0188", kind: "normal" },
  { day: 9, code: "GRN-0951", kind: "normal" },
  { day: 24, code: "CERT-01", kind: "normal" },
  { day: 36, code: "ALERT-01", kind: "alert" },
  { day: 54, code: "PAY-01", kind: "normal" },
  { day: 66, code: "REVIEW", kind: "review" },
  { day: 80, code: "FCST-90", kind: "normal" },
];

export function clamp(x: number, min = 0, max = 1): number {
  return Math.min(max, Math.max(min, x));
}

export function smoothstep(x: number): number {
  const t = clamp(x);
  return t * t * (3 - 2 * t);
}

/** Earned progress ratio [0..1] on day `d`. */
export function progress(d: number): number {
  return smoothstep(clamp(d / 96));
}

/** Planned value (thousand EGP) on day `d`. */
export function planned(d: number): number {
  return smoothstep(clamp(d / PROJECT_DAYS)) * BUDGET_K;
}

/** Earned value (thousand EGP) on day `d`. */
export function earned(d: number): number {
  return BUDGET_K * progress(d);
}

/** Day on which the cement overrun stops given the user's decision. */
export function stopDayForDecision(decision: Decision): number {
  return decision === "approve" ? CONNECT_ALERT_DAY : TODAY_FOUND_DAY;
}

/** Cumulative leak (thousand EGP) on day `d` when stopped on `stopDay`. */
export function leak(d: number, stopDay: number): number {
  return LEAK_RATE_K_PER_DAY * Math.max(0, Math.min(d, stopDay) - LEAK_START_DAY);
}

/** Actual cost (thousand EGP) with Bonyan on day `d`. */
export function actualConnect(d: number, decision: Decision): number {
  return earned(d) + leak(d, stopDayForDecision(decision));
}

/** Actual cost (thousand EGP) under today's way on day `d`. */
export function actualToday(d: number): number {
  return earned(d) + leak(d, TODAY_FOUND_DAY);
}

/** Format thousand-EGP value as millions with 2 decimals (e.g. 720 -> "0.72"). */
export function formatMillions(valueK: number): string {
  return (valueK / 1000).toFixed(2);
}

/** Completion [0..1] for floor `floorIndex` (0..7) on day `d`. */
export function floorProgress(d: number, floorIndex: number): number {
  return clamp(progress(d) * 8 - floorIndex);
}

/** Whether floor `floorIndex` is currently affected by an open leak on day `d`. */
export function isFloorLeaking(
  d: number,
  floorIndex: number,
  decision: Decision,
): boolean {
  const stop = stopDayForDecision(decision);
  if (d <= LEAK_START_DAY || d >= stop) return false;
  const leakStartFloor = Math.floor(progress(LEAK_START_DAY) * 8);
  return floorIndex >= leakStartFloor && floorProgress(d, floorIndex) > 0;
}

/** Spend (thousand EGP) for a single floor on day `d`. */
export function floorSpendK(
  d: number,
  floorIndex: number,
  decision: Decision,
): number {
  const pkg = WORK_PACKAGES[floorIndex];
  if (!pkg) return 0;
  const f = floorProgress(d, floorIndex);
  const leaking = isFloorLeaking(d, floorIndex, decision);
  return pkg.budgetK * f * (leaking ? 1.12 : 1);
}
