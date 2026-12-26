import { describe, expect, it } from "vitest";
import type { EarnedValueSnapshot } from "./api";
import { buildSnapshotComparison } from "./snapshot-comparison";

const snapshot = (overrides: Partial<EarnedValueSnapshot> = {}): EarnedValueSnapshot => ({
  id: "snap-1",
  projectId: "project-1",
  workPackageId: null,
  statusDate: "2026-11-30",
  formulaVersion: "ev-v1",
  budgetId: "budget-1",
  budgetVersion: 1,
  baselineId: null,
  baselineVersion: null,
  bac: 1000,
  plannedPercent: 40,
  progressRecordId: null,
  progressVersion: null,
  actualPercent: 35,
  accruedCost: 380,
  pv: 400,
  ev: 350,
  cv: -30,
  sv: -50,
  cpi: 0.921,
  spi: 0.875,
  createdAt: "2026-11-30T10:00:00Z",
  ...overrides,
});

const rowFor = (rows: ReturnType<typeof buildSnapshotComparison>, key: string) =>
  rows.find((row) => row.key === key);

describe("buildSnapshotComparison", () => {
  it("subtracts the older value from the newer value", () => {
    const rows = buildSnapshotComparison(
      snapshot(),
      snapshot({ ev: 500, accruedCost: 470, cpi: 1.06, actualPercent: 45 }),
    );

    expect(rowFor(rows, "ev")).toMatchObject({ from: 350, to: 500, delta: 150, kind: "money" });
    expect(rowFor(rows, "ac")).toMatchObject({ from: 380, to: 470, delta: 90 });
    expect(rowFor(rows, "cpi")).toMatchObject({ from: 0.921, to: 1.06, kind: "index" });
    expect(rowFor(rows, "actualPercent")).toMatchObject({
      from: 35,
      to: 45,
      delta: 10,
      kind: "percent",
    });
  });

  it("keeps a delta null when a side is missing", () => {
    const rows = buildSnapshotComparison(
      snapshot({ ev: null, spi: undefined as unknown as number | null }),
      snapshot({ ev: 500, spi: 0.9 }),
    );

    expect(rowFor(rows, "ev")).toMatchObject({ from: null, to: 500, delta: null });
    expect(rowFor(rows, "spi")).toMatchObject({ from: null, to: 0.9, delta: null });
  });

  it("reports a zero change as zero", () => {
    const rows = buildSnapshotComparison(snapshot(), snapshot());
    expect(rowFor(rows, "ev")?.delta).toBe(0);
    expect(rowFor(rows, "spi")?.delta).toBe(0);
  });

  it("accepts decimal strings from the API", () => {
    const rows = buildSnapshotComparison(
      snapshot({ cpi: "0.95" as unknown as number }),
      snapshot({ cpi: "1.10" as unknown as number }),
    );
    expect(rowFor(rows, "cpi")?.delta).toBeCloseTo(0.15, 10);
  });
});
