import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type QueryParamsFor,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface WorkPackageItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn?: string | null;
  tradeCode: string;
  status: string;
}

export interface TradeItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn?: string | null;
}

export type ListWorkPackagesParams = QueryParamsFor<"/api/v1/core/work-packages", "get">;
export type CreateWorkPackageBody = RequestBodyFor<"/api/v1/core/work-packages", "post">;

export function listWorkPackages(
  query?: ListWorkPackagesParams,
  signal?: AbortSignal,
): Promise<ApiResponse<{ items: WorkPackageItem[] }>> {
  return openapiRequest("/api/v1/core/work-packages", "get", {
    query,
    signal,
  }) as unknown as Promise<ApiResponse<{ items: WorkPackageItem[] }>>;
}

export function createWorkPackage(body: CreateWorkPackageBody) {
  return openapiRequest("/api/v1/core/work-packages", "post", { body });
}

export function listTrades(signal?: AbortSignal): Promise<ApiResponse<TradeItem[]>> {
  return openapiRequest("/api/v1/core/trades", "get", { signal }) as unknown as Promise<
    ApiResponse<TradeItem[]>
  >;
}
