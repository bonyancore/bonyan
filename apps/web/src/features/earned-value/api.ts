import { openapiRequest } from "@/lib/api/openapi";

export interface EarnedValueView {
  projectId: string;
  workPackageId: string | null;
  statusDate: string;
  formulaVersion: string;
  budgetId: string;
  budgetVersion: number;
  currency: string;
  bac: number | null;
  plannedPercent: number | null;
  actualPercent: number | null;
  accruedCost: number | null;
  pv: number | null;
  ev: number | null;
  cv: number | null;
  sv: number | null;
  cpi: number | null;
  spi: number | null;
  missingInputs: string[];
}

export interface SCurvePoint {
  statusDate: string;
  pv: number | null;
  ev: number | null;
  ac: number | null;
}

export interface SCurveView {
  projectId: string;
  workPackageId: string | null;
  from: string;
  to: string;
  formulaVersion: string;
  points: SCurvePoint[];
  missingInputs: string[];
}

export interface EarnedValueSnapshot {
  id: string;
  projectId: string;
  workPackageId: string | null;
  statusDate: string;
  formulaVersion: string;
  budgetId: string;
  budgetVersion: number;
  baselineId: string | null;
  baselineVersion: number | null;
  bac: number | null;
  plannedPercent: number | null;
  progressRecordId: string | null;
  progressVersion: number | null;
  actualPercent: number | null;
  accruedCost: number | null;
  pv: number | null;
  ev: number | null;
  cv: number | null;
  sv: number | null;
  cpi: number | null;
  spi: number | null;
  createdAt: string;
}

export async function getEarnedValue(
  params: { projectId: string; statusDate?: string; workPackageId?: string },
  signal?: AbortSignal,
): Promise<EarnedValueView> {
  const res = await openapiRequest("/api/v1/cost/earned-value", "get", {
    query: params as never,
    signal,
  });
  return res.data as unknown as EarnedValueView;
}

export async function getEarnedValueSCurve(
  params: { projectId: string; from?: string; to?: string; workPackageId?: string },
  signal?: AbortSignal,
): Promise<SCurveView> {
  const res = await openapiRequest("/api/v1/cost/earned-value/s-curve", "get", {
    query: params as never,
    signal,
  });
  return res.data as unknown as SCurveView;
}

export async function listEarnedValueSnapshots(
  params: { projectId: string; workPackageId?: string },
  signal?: AbortSignal,
): Promise<EarnedValueSnapshot[]> {
  const res = await openapiRequest("/api/v1/cost/earned-value/snapshots", "get", {
    query: params as never,
    signal,
  });
  return (res.data as unknown as EarnedValueSnapshot[]) ?? [];
}

export async function createEarnedValueSnapshot(body: {
  projectId: string;
  statusDate: string;
  workPackageId?: string | null;
}): Promise<EarnedValueSnapshot> {
  const res = await openapiRequest("/api/v1/cost/earned-value/snapshots", "post", {
    body: {
      projectId: body.projectId,
      statusDate: body.statusDate,
      workPackageId: body.workPackageId ?? null,
    },
    headers: { "Idempotency-Key": crypto.randomUUID() },
  });
  return res.data as unknown as EarnedValueSnapshot;
}
