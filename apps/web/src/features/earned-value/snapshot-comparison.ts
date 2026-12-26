import type { EarnedValueSnapshot } from "./api";

export type SnapshotMetricKey =
  | "ev"
  | "ac"
  | "cv"
  | "sv"
  | "cpi"
  | "spi"
  | "plannedPercent"
  | "actualPercent";

export interface SnapshotMetricRow {
  key: SnapshotMetricKey;
  from: number | null;
  to: number | null;
  /** Newer value minus older value, or null when either side is missing. */
  delta: number | null;
  kind: "money" | "index" | "percent";
}

const METRICS: {
  key: SnapshotMetricKey;
  field: keyof EarnedValueSnapshot;
  kind: SnapshotMetricRow["kind"];
}[] = [
  { key: "ev", field: "ev", kind: "money" },
  { key: "ac", field: "accruedCost", kind: "money" },
  { key: "cv", field: "cv", kind: "money" },
  { key: "sv", field: "sv", kind: "money" },
  { key: "cpi", field: "cpi", kind: "index" },
  { key: "spi", field: "spi", kind: "index" },
  { key: "plannedPercent", field: "plannedPercent", kind: "percent" },
  { key: "actualPercent", field: "actualPercent", kind: "percent" },
];

function toNumber(value: unknown): number | null {
  if (value === null || value === undefined || value === "") {
    return null;
  }
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

/**
 * Builds the metric rows for a snapshot comparison. Values come straight from
 * the stored snapshots, and a delta stays null when either snapshot lacks the
 * value, so a missing input never shows as a zero change.
 */
export function buildSnapshotComparison(
  from: EarnedValueSnapshot,
  to: EarnedValueSnapshot,
): SnapshotMetricRow[] {
  return METRICS.map(({ key, field, kind }) => {
    const older = toNumber(from[field]);
    const newer = toNumber(to[field]);
    return {
      key,
      kind,
      from: older,
      to: newer,
      delta: older === null || newer === null ? null : newer - older,
    };
  });
}
