import type { ProjectDashboard, TradeScorecardRow } from "@/features/reporting/api";

export type ProgressHealthState = "ahead" | "on_track" | "behind" | "unavailable";

export interface ProgressHealth {
  state: ProgressHealthState;
  /** Percentage points between actual and planned. Positive means ahead. */
  deltaPoints: number | null;
}

/** Compare actual against planned progress. Null inputs stay unavailable, never zero. */
export function progressHealth(
  actualPct: number | null | undefined,
  plannedPct: number | null | undefined,
): ProgressHealth {
  if (actualPct == null || plannedPct == null) {
    return { state: "unavailable", deltaPoints: null };
  }
  const deltaPoints = Math.round((actualPct - plannedPct) * 100);
  if (deltaPoints <= -2) return { state: "behind", deltaPoints };
  if (deltaPoints >= 2) return { state: "ahead", deltaPoints };
  return { state: "on_track", deltaPoints };
}

export type FinancialKey =
  | "budget"
  | "committed"
  | "accrued"
  | "invoiced"
  | "paid"
  | "forecast"
  | "variance"
  | "cpi"
  | "spi";

export interface FinancialMeasure {
  key: FinancialKey;
  value: number | null;
  kind: "money" | "ratio";
  href: string;
}

/**
 * Project cost position as separate, named measures. Each value comes straight
 * from the reporting dashboard; nothing is substituted or defaulted to zero.
 */
export function financialMeasures(cost: ProjectDashboard["cost"]): FinancialMeasure[] {
  if (!cost) return [];
  return [
    { key: "budget", value: cost.budget, kind: "money", href: "/cost/budgets" },
    { key: "committed", value: cost.committed, kind: "money", href: "/procurement/purchase-orders" },
    { key: "accrued", value: cost.accrued, kind: "money", href: "/procurement/goods-receipts" },
    { key: "invoiced", value: cost.invoiced, kind: "money", href: "/procurement/supplier-invoices" },
    { key: "paid", value: cost.paid, kind: "money", href: "/cash/payables" },
    { key: "forecast", value: cost.eac, kind: "money", href: "/cost/earned-value" },
    { key: "variance", value: cost.overrun, kind: "money", href: "/cost/earned-value" },
    { key: "cpi", value: cost.cpi, kind: "ratio", href: "/cost/earned-value" },
    { key: "spi", value: cost.spi, kind: "ratio", href: "/cost/earned-value" },
  ];
}

export const PIPELINE_SAMPLE_LIMIT = 200;

export interface PipelineCounts {
  requested: number;
  ordered: number;
  delivered: number;
  invoiced: number;
}

export interface PipelineSummary {
  counts: PipelineCounts;
  /** True when a source list hit the page cap, so counts may be incomplete. */
  sampled: boolean;
}

export function derivePipeline(
  poItems: { id: string; status: string }[],
  receiptItems: { purchaseOrderId: string; status: string }[],
  invoiceItems: { purchaseOrderId: string; status: string }[],
): PipelineSummary {
  const receivedPoIds = new Set(
    receiptItems
      .filter((r) => r.status !== "cancelled" && r.status !== "reversed")
      .map((r) => r.purchaseOrderId),
  );
  const invoicedPoIds = new Set(
    invoiceItems
      .filter((i) => i.status !== "cancelled" && i.status !== "reversed")
      .map((i) => i.purchaseOrderId),
  );

  const counts: PipelineCounts = { requested: 0, ordered: 0, delivered: 0, invoiced: 0 };
  for (const po of poItems) {
    if (po.status === "cancelled") continue;
    if (invoicedPoIds.has(po.id)) counts.invoiced += 1;
    else if (receivedPoIds.has(po.id)) counts.delivered += 1;
    else if (po.status === "draft" || po.status === "pending_approval") counts.requested += 1;
    else counts.ordered += 1;
  }

  const sampled =
    poItems.length >= PIPELINE_SAMPLE_LIMIT ||
    receiptItems.length >= PIPELINE_SAMPLE_LIMIT ||
    invoiceItems.length >= PIPELINE_SAMPLE_LIMIT;

  return { counts, sampled };
}

export interface PackageRow {
  id: string;
  name: string;
  /** Fractions (0.4 = 40%). Null means no source value yet. */
  actual: number | null;
  planned: number | null;
  cpi: number | null;
  spi: number | null;
  status: string;
}

export function packageRows(rows: TradeScorecardRow[]): PackageRow[] {
  return rows.map((row) => ({
    id: row.workPackageId,
    name: [row.nameAr ?? row.code ?? row.workPackageId, row.zoneName ?? row.zoneCode]
      .filter(Boolean)
      .join(" — "),
    actual: row.actualPct,
    planned: row.plannedPct,
    cpi: row.cost?.cpi ?? null,
    spi: row.cost?.spi ?? null,
    status: row.status,
  }));
}

/** Work packages the backend classified as late or at risk. */
export function attentionPackages(rows: PackageRow[]): PackageRow[] {
  return rows.filter((row) => row.status === "late" || row.status === "at_risk");
}
