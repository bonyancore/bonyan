import { openapiRequest } from "@/lib/api/openapi";

export interface CostPeriod {
  id: string;
  projectId: string;
  year: number;
  month: number;
  status: string;
  preparedBy: string | null;
  preparedAt: string | null;
  closedBy: string | null;
  closedAt: string | null;
  reopenedBy: string | null;
  reopenedAt: string | null;
  reopenReason: string | null;
  snapshotVersion: number;
  rowVersion: number;
}

export function listCostPeriods(projectId: string, year?: number, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cost/periods", "get", {
    query: { projectId, year } as never,
    signal,
  });
}

export function getCostPeriod(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cost/periods/{id}", "get", {
    pathParams: { id },
    signal,
  });
}

export function getOrCreateCostPeriod(projectId: string, year: number, month: number) {
  return openapiRequest("/api/v1/cost/periods", "post", {
    body: { projectId, year, month },
    headers: { "Idempotency-Key": crypto.randomUUID() },
  });
}

export function prepareCostPeriod(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/cost/periods/{id}/prepare", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function closeCostPeriod(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/cost/periods/{id}/close", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function reopenCostPeriod(id: string, reason: string, ifMatch: string) {
  return openapiRequest("/api/v1/cost/periods/{id}/reopen", "post", {
    pathParams: { id },
    body: { reason },
    ifMatch,
  });
}