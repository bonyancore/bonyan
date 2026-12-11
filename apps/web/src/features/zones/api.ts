import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface ZoneItem {
  id: string;
  projectId: string;
  parentId: string | null;
  code: string;
  nameAr: string;
  nameEn: string | null;
  zoneType: string;
  status: string;
  path: string;
  depth: number;
  sortOrder: number;
  levelNo: number | null;
  grossAreaM2: number | null;
  rowVersion: number;
}

export type CreateZoneBody = RequestBodyFor<"/api/v1/core/projects/{id}/zones", "post">;
export type UpdateZoneBody = RequestBodyFor<"/api/v1/core/zones/{zid}", "patch">;
export type MoveZoneBody = RequestBodyFor<"/api/v1/core/zones/{zid}/move", "post">;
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

export function renameZone(zoneId: string, body: UpdateZoneBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/zones/{zid}", "patch", {
    pathParams: { zid: zoneId },
    body,
    ifMatch,
  });
}

export function moveZone(zoneId: string, body: MoveZoneBody, ifMatch?: string) {
  return openapiRequest("/api/v1/core/zones/{zid}/move", "post", {
    pathParams: { zid: zoneId },
    body,
    ...(ifMatch ? { ifMatch } : {}),
  });
}

export function archiveZone(zoneId: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/zones/{zid}/archive", "post", {
    pathParams: { zid: zoneId },
    ...(ifMatch ? { ifMatch } : {}),
  });
}

export function generateFloors(projectId: string, body: GenerateFloorsBody) {
  return openapiRequest("/api/v1/core/projects/{id}/zones:generate-floors", "post", {
    pathParams: { id: projectId },
    body,
  });
}