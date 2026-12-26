import { openapiRequest } from "@/lib/api/openapi";

export interface ProgressEntry {
  id: string;
  entryNo: string;
  projectId: string;
  workPackageId: string;
  activityId: string;
  zoneId: string | null;
  entryDate: string;
  method: string;
  quantityDone: number | null;
  cumulativeQuantity: number | null;
  unitCode: string | null;
  reportedPct: number;
  verifiedQty: number | null;
  verifiedPct: number | null;
  status: string;
  enteredBy: string;
  verifiedBy: string | null;
  reason: string | null;
  version: number;
  rowVersion: number;
}

export async function listProgressEntries(
  projectId: string,
  signal?: AbortSignal,
): Promise<ProgressEntry[]> {
  const res = await openapiRequest("/api/v1/planning/progress-entries", "get", {
    query: { projectId } as never,
    signal,
  });
  return (res.data as unknown as ProgressEntry[]) ?? [];
}

export async function listVerificationQueue(
  projectId: string,
  signal?: AbortSignal,
): Promise<ProgressEntry[]> {
  const res = await openapiRequest(
    "/api/v1/planning/progress-entries/verification-queue",
    "get",
    {
      query: { projectId } as never,
      signal,
    },
  );
  return (res.data as unknown as ProgressEntry[]) ?? [];
}

export async function createProgressEntry(body: {
  activityId: string;
  entryDate: string;
  quantityDone?: number | null;
  unitCode?: string | null;
  milestoneDone?: boolean | null;
}): Promise<ProgressEntry> {
  const res = await openapiRequest("/api/v1/planning/progress-entries", "post", {
    body: {
      activityId: body.activityId,
      entryDate: body.entryDate,
      quantityDone: body.quantityDone ?? null,
      unitCode: body.unitCode ?? null,
      milestoneDone: body.milestoneDone ?? null,
      stages: null,
    },
  });
  return res.data as unknown as ProgressEntry;
}

export async function verifyProgressEntry(
  id: string,
  verifiedQty: number | null,
  ifMatch: string,
): Promise<ProgressEntry> {
  const res = await openapiRequest("/api/v1/planning/progress-entries/{id}/verify", "post", {
    pathParams: { id },
    body: { verifiedQty },
    ifMatch,
  });
  return res.data as unknown as ProgressEntry;
}

export async function rejectProgressEntry(
  id: string,
  reason: string,
  ifMatch: string,
): Promise<ProgressEntry> {
  const res = await openapiRequest("/api/v1/planning/progress-entries/{id}/reject", "post", {
    pathParams: { id },
    body: { reason },
    ifMatch,
  });
  return res.data as unknown as ProgressEntry;
}

export async function bulkVerifyProgressEntries(ids: string[]): Promise<unknown> {
  const res = await openapiRequest("/api/v1/planning/progress-entries/bulk-verify", "post", {
    body: { ids },
  });
  return res.data;
}

export async function correctProgressEntry(
  id: string,
  body: {
    entryDate: string | null;
    quantityDone: number | null;
    unitCode: string | null;
    milestoneDone?: boolean | null;
    reason: string;
  },
  ifMatch: string,
): Promise<ProgressEntry> {
  const res = await openapiRequest("/api/v1/planning/progress-entries/{id}/correct", "post", {
    pathParams: { id },
    body: {
      entryDate: body.entryDate,
      quantityDone: body.quantityDone,
      unitCode: body.unitCode,
      milestoneDone: body.milestoneDone ?? null,
      stages: null,
      reason: body.reason,
    },
    ifMatch,
  });
  return res.data as unknown as ProgressEntry;
}
