import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface CostCodeItem {
  id: string;
  code: string;
  parentId: string | null;
  level: number;
  path: string;
  nameAr: string;
  nameEn: string;
  tradeId: string | null;
  category: string | null;
  isPostable: boolean;
  defaultUnitCode: string | null;
  isActive: boolean;
  sortOrder: number;
  rowVersion: number;
  warnings: string[] | null;
}

export type CreateCostCodeBody = RequestBodyFor<"/api/v1/core/cost-codes", "post">;
export type UpdateCostCodeBody = RequestBodyFor<"/api/v1/core/cost-codes/{id}", "patch">;
export type MoveCostCodeBody = RequestBodyFor<"/api/v1/core/cost-codes/{id}/move", "post">;

export function listCostCodes(
  query?: { parentId?: string; isActive?: boolean },
  signal?: AbortSignal,
): Promise<ApiResponse<CostCodeItem[]>> {
  return openapiRequest("/api/v1/core/cost-codes", "get", {
    query: query as never,
    signal,
  }) as unknown as Promise<ApiResponse<CostCodeItem[]>>;
}

export function getCostCodeTree(signal?: AbortSignal): Promise<ApiResponse<CostCodeItem[]>> {
  return openapiRequest("/api/v1/core/cost-codes/tree", "get", {
    signal,
  }) as unknown as Promise<ApiResponse<CostCodeItem[]>>;
}

export function getCostCode(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/cost-codes/{id}", "get", {
    pathParams: { id },
    signal,
  });
}

export function createCostCode(body: CreateCostCodeBody) {
  return openapiRequest("/api/v1/core/cost-codes", "post", { body });
}

export function updateCostCode(id: string, body: UpdateCostCodeBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/cost-codes/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function deactivateCostCode(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/cost-codes/{id}/deactivate", "post", {
    pathParams: { id },
    ...(ifMatch ? { ifMatch } : {}),
  });
}

export function reactivateCostCode(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/cost-codes/{id}/reactivate", "post", {
    pathParams: { id },
    ...(ifMatch ? { ifMatch } : {}),
  });
}

export function getCostCodeUsage(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/cost-codes/{id}/usage", "get", {
    pathParams: { id },
    signal,
  });
}

export function moveCostCode(id: string, body: MoveCostCodeBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/cost-codes/{id}/move", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}