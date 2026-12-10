import type { ApiResponse } from "@/lib/api/client";
import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

export interface ProjectMemberItem {
  userId: string;
  email?: string | null;
  displayName?: string | null;
  roleCode?: string | null;
  isActive?: boolean;
  assignedAt?: string | null;
}

export interface MyPermissionsResponse {
  permissions?: string[];
  visibleProjectIds?: string[];
}

export type AddProjectMemberBody = RequestBodyFor<
  "/api/v1/platform/projects/{projectId}/members",
  "post"
>;
export type UpdateProjectMemberBody = RequestBodyFor<
  "/api/v1/platform/projects/{projectId}/members/{userId}",
  "patch"
>;

export function listProjectMembers(
  projectId: string,
  signal?: AbortSignal,
): Promise<ApiResponse<ProjectMemberItem[]>> {
  return openapiRequest("/api/v1/platform/projects/{projectId}/members", "get", {
    pathParams: { projectId },
    signal,
  }) as unknown as Promise<ApiResponse<ProjectMemberItem[]>>;
}

export function addProjectMember(projectId: string, body: AddProjectMemberBody) {
  return openapiRequest("/api/v1/platform/projects/{projectId}/members", "post", {
    pathParams: { projectId },
    body,
  });
}

export function updateProjectMember(
  projectId: string,
  userId: string,
  body: UpdateProjectMemberBody,
) {
  return openapiRequest("/api/v1/platform/projects/{projectId}/members/{userId}", "patch", {
    pathParams: { projectId, userId },
    body,
  });
}

export function removeProjectMember(projectId: string, userId: string) {
  return openapiRequest("/api/v1/platform/projects/{projectId}/members/{userId}", "delete", {
    pathParams: { projectId, userId },
  });
}

export function getMyPermissions(
  projectId?: string,
  signal?: AbortSignal,
): Promise<ApiResponse<MyPermissionsResponse>> {
  return openapiRequest("/api/v1/platform/me/permissions", "get", {
    query: projectId ? { projectId } : undefined,
    signal,
  }) as unknown as Promise<ApiResponse<MyPermissionsResponse>>;
}
