import { describe, expect, it } from "vitest";
import {
  attentionPackages,
  derivePipeline,
  financialMeasures,
  packageRows,
  PIPELINE_SAMPLE_LIMIT,
  progressHealth,
} from "./model";

describe("progressHealth", () => {
  it("marks actual below planned as behind", () => {
    expect(progressHealth(0.4, 0.5)).toEqual({ state: "behind", deltaPoints: -10 });
  });

  it("marks actual above planned as ahead", () => {
    expect(progressHealth(0.55, 0.5)).toEqual({ state: "ahead", deltaPoints: 5 });
  });

  it("marks a small gap as on track", () => {
    expect(progressHealth(0.5, 0.5)).toEqual({ state: "on_track", deltaPoints: 0 });
  });

  it("keeps null progress unavailable instead of zero", () => {
    expect(progressHealth(null, 0.5)).toEqual({ state: "unavailable", deltaPoints: null });
    expect(progressHealth(0.5, null)).toEqual({ state: "unavailable", deltaPoints: null });
  });
});

describe("financialMeasures", () => {
  it("returns no measures when cost is hidden", () => {
    expect(financialMeasures(null)).toEqual([]);
  });

  it("keeps null values as null and never labels committed cost as contract value", () => {
    const measures = financialMeasures({
      currency: "EGP",
      budget: null,
      committed: 1000,
      accrued: null,
      invoiced: null,
      paid: null,
      cpi: null,
      spi: 0.92,
      eac: null,
      overrun: null,
    });
    expect(measures.map((m) => m.key)).toEqual([
      "budget",
      "committed",
      "accrued",
      "invoiced",
      "paid",
      "forecast",
      "variance",
      "cpi",
      "spi",
    ]);
    expect(measures.find((m) => m.key === "budget")?.value).toBeNull();
    expect(measures.find((m) => m.key === "committed")?.value).toBe(1000);
    expect(measures.find((m) => m.key === "spi")?.value).toBe(0.92);
  });
});

describe("derivePipeline", () => {
  it("assigns purchase orders to their latest reached stage", () => {
    const result = derivePipeline(
      [
        { id: "po-1", status: "draft" },
        { id: "po-2", status: "issued" },
        { id: "po-3", status: "issued" },
        { id: "po-4", status: "issued" },
        { id: "po-5", status: "cancelled" },
      ],
      [
        { purchaseOrderId: "po-3", status: "posted" },
        { purchaseOrderId: "po-4", status: "posted" },
      ],
      [{ purchaseOrderId: "po-4", status: "approved" }],
    );
    expect(result.counts).toEqual({ requested: 1, ordered: 1, delivered: 1, invoiced: 1 });
    expect(result.sampled).toBe(false);
  });

  it("flags counts as sampled when a source list reaches the page cap", () => {
    const many = Array.from({ length: PIPELINE_SAMPLE_LIMIT }, (_, i) => ({
      id: `po-${i}`,
      status: "issued",
    }));
    const result = derivePipeline(many, [], []);
    expect(result.sampled).toBe(true);
    expect(result.counts.ordered).toBe(PIPELINE_SAMPLE_LIMIT);
  });
});

describe("packageRows", () => {
  it("keeps null progress and selects late or at-risk packages", () => {
    const rows = packageRows([
      {
        workPackageId: "wp-1",
        code: "WP-01",
        nameAr: "Concrete",
        status: "late",
        statusReasons: [],
        plannedPct: 0.5,
        actualPct: null,
        cost: null,
      },
      {
        workPackageId: "wp-2",
        code: "WP-02",
        nameAr: "Steel",
        status: "on_track",
        statusReasons: [],
        plannedPct: 0.5,
        actualPct: 0.5,
        cost: null,
      },
      {
        workPackageId: "wp-3",
        code: "WP-03",
        nameAr: "MEP",
        status: "at_risk",
        statusReasons: [],
        plannedPct: 0.4,
        actualPct: 0.3,
        cost: null,
      },
    ]);
    expect(rows[0].actual).toBeNull();
    expect(attentionPackages(rows).map((r) => r.id)).toEqual(["wp-1", "wp-3"]);
  });
});
