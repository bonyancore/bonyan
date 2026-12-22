import { openapiRequest } from "@/lib/api/openapi";

export interface CostFinancialSource {
  sourceType: string;
  sourceId: string;
  measure: string;
  amountBase: number;
  entryCount: number;
  latestPostingDate: string;
}

export interface CostFinancialRow {
  id: string;
  budget: number | null;
  committed: number | null;
  accrued: number | null;
  invoiced: number | null;
  paid: number | null;
  openCommitment: number | null;
  accruedNotPaid: number | null;
  plannedPercent: number | null;
  pv: number | null;
  ev: number | null;
  eac: number | null;
  costVariance: number | null;
  forecastVariance: number | null;
  cpi: number | null;
  spi: number | null;
  sources: CostFinancialSource[];
}

export interface CostFinancialsView {
  projectId: string;
  asOf: string;
  currency: string;
  groupBy: "work_package" | "cost_code";
  rows: CostFinancialRow[];
}

export async function getCostFinancials(
  params: { projectId: string; groupBy: "work_package" | "cost_code"; asOf?: string },
  signal?: AbortSignal,
): Promise<CostFinancialsView> {
  const path =
    params.groupBy === "cost_code"
      ? "/api/v1/cost/financials/cost-codes"
      : "/api/v1/cost/financials/work-packages";
  const res = await openapiRequest(path, "get", {
    query: { projectId: params.projectId, asOf: params.asOf || undefined } as never,
    signal,
  });
  return res.data as unknown as CostFinancialsView;
}
