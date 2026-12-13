import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface UnitItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  symbolAr: string | null;
  symbolEn: string | null;
  dimension: string;
  baseUnitCode: string | null;
  toBaseFactor: number | null;
  quantityDecimals: number;
  isSystem: boolean;
  isActive: boolean;
  sortOrder: number;
  rowVersion: number;
}

export type CreateUnitBody = RequestBodyFor<"/api/v1/core/units", "post">;
export type UpdateUnitBody = RequestBodyFor<"/api/v1/core/units/{id}", "patch">;

export function listUnits(
  query?: { dimension?: string; isActive?: boolean },
  signal?: AbortSignal,
): Promise<ApiResponse<UnitItem[]>> {
  return openapiRequest("/api/v1/core/units", "get", {
    query: query as never,
    signal,
  }) as unknown as Promise<ApiResponse<UnitItem[]>>;
}

export function convertUnit(body: { qty: number; fromUnitCode: string; toUnitCode: string; materialId?: string }) {
  return openapiRequest("/api/v1/core/units/convert", "post", {
    body: { qty: body.qty, fromUnitCode: body.fromUnitCode, toUnitCode: body.toUnitCode, materialId: body.materialId ?? null } as never,
  });
}

export function createUnit(body: CreateUnitBody) {
  return openapiRequest("/api/v1/core/units", "post", { body });
}

export function updateUnit(id: string, body: UpdateUnitBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/units/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function deactivateUnit(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/units/{id}/deactivate", "post", {
    pathParams: { id },
    ...(ifMatch ? { ifMatch } : {}),
  });
}

export function reactivateUnit(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/units/{id}/reactivate", "post", {
    pathParams: { id },
    ...(ifMatch ? { ifMatch } : {}),
  });
}