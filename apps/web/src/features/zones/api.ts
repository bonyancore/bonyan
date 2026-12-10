import type { ApiResponse } from "@/lib/api/client";
import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

export interface ZoneItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn?: string | null;
  zoneType: string;
  isArchived?: boolean;
}

export type CreateZoneBody = RequestBodyFor<"/api/v1/core/projects/{id}/zones", "post">;
export type UpdateZoneBody = RequestBodyFor<"/api/v1/core/zones/{zid}", "patch">;
export type GenerateFloorsBody = RequestBodyFor<
  "/api/v1/core/projects/{id}/zones:generate-floors",
  "post"
>;

export function listProjectZones(
  projectId: string,
  signal?: AbortSignal,
): Promise<ApiResponse<ZoneItem[]>> {
  return openapiRequest("/api/v1/core/projects/{id}/zones", "get", {
    pathParams: { id: projectId },
    signal,
  }) as unknown as Promise<ApiResponse<ZoneItem[]>>;
}

export function createProjectZone(projectId: string, body: CreateZoneBody) {
  return openapiRequest("/api/v1/core/projects/{id}/zones", "post", {
    pathParams: { id: projectId },
    body,
  });
}

export function getZone(zoneId: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/zones/{zid}", "get", {
    pathParams: { zid: zoneId },
    signal,
  });
}

export function updateZone(zoneId: string, body: UpdateZoneBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/zones/{zid}", "patch", {
    pathParams: { zid: zoneId },
    body,
    ifMatch,
  });
}

export function generateFloors(projectId: string, body: GenerateFloorsBody) {
  return openapiRequest("/api/v1/core/projects/{id}/zones:generate-floors", "post", {
    pathParams: { id: projectId },
    body,
  });
}
