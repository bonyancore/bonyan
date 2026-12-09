import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";

export type CreateRoleRequest = components["schemas"]["CreateRoleRequest"];
export type UpdateRoleRequest = components["schemas"]["UpdateRoleRequest"];
export type SetRolePermissionsRequest = components["schemas"]["SetRolePermissionsRequest"];
export type SetRoleLimitsRequest = components["schemas"]["SetRoleLimitsRequest"];
export type AssignUserRolesRequest = components["schemas"]["AssignUserRolesRequest"];
export type RoleLimitInput = components["schemas"]["RoleLimitInput"];
export type RolePermissionGrantInput = components["schemas"]["RolePermissionGrantInput"];

export type RolePermissionEntry =
  | string
  | { code?: string; permissionCode?: string; module?: string };

export interface RoleSummary {
  id: string;
  code?: string;
  name?: string;
  nameAr?: string | null;
  nameEn?: string | null;
  description?: string | null;
  isSystem?: boolean;
  permissions?: RolePermissionEntry[];
}

export interface PermissionItem {
  code?: string;
  name?: string;
  module?: string;
  description?: string | null;
}

export async function fetchRoleDetail(id: string): Promise<RoleSummary> {
  const res = await openapiRequest("/api/v1/platform/roles/{id}", "get", {
    pathParams: { id },
  });
  return (res.data as unknown as RoleSummary) ?? { id };
}

export async function fetchRoles(): Promise<RoleSummary[]> {
  const res = await openapiRequest("/api/v1/platform/roles", "get");
  const raw = res.data as unknown as RoleSummary[] | { items?: RoleSummary[] } | undefined;
  const list = Array.isArray(raw) ? raw : Array.isArray(raw?.items) ? raw.items : [];

  return Promise.all(
    list.map(async (role) => {
      if (Array.isArray(role.permissions) && role.permissions.length > 0) {
        return role;
      }
      try {
        const detail = await fetchRoleDetail(role.id);
        return { ...role, ...detail };
      } catch {
        return role;
      }
    }),
  );
}

export async function fetchPermissionsCatalogue(): Promise<PermissionItem[]> {
  const res = await openapiRequest("/api/v1/platform/permissions", "get");
  const raw = res.data as unknown as PermissionItem[] | { items?: PermissionItem[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function createRole(body: CreateRoleRequest): Promise<RoleSummary> {
  const res = await openapiRequest("/api/v1/platform/roles", "post", { body });
  return (res.data as unknown as RoleSummary) ?? { id: "" };
}

export async function deleteRole(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}", "delete", {
    pathParams: { id },
  });
}

export async function setRolePermissions(
  id: string,
  body: SetRolePermissionsRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}/permissions", "put", {
    pathParams: { id },
    body,
  });
}

export async function setRoleLimits(
  id: string,
  body: SetRoleLimitsRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}/limits", "put", {
    pathParams: { id },
    body,
  });
}

export async function assignUserRoles(
  userId: string,
  body: AssignUserRolesRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/users/{id}/roles", "put", {
    pathParams: { id: userId },
    body,
  });
}

export async function updateRole(id: string, body: UpdateRoleRequest): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}", "patch", {
    pathParams: { id },
    body,
  });
}

export async function fetchMyPermissions(): Promise<unknown> {
  const res = await openapiRequest("/api/v1/platform/me/permissions", "get");
  return res.data;
}

export async function fetchProjectMembers(projectId: string): Promise<unknown[]> {
  const res = await openapiRequest("/api/v1/platform/projects/{projectId}/members", "get", {
    pathParams: { projectId },
  });
  const raw = res.data as unknown as unknown[] | { items?: unknown[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function addProjectMember(
  projectId: string,
  body: components["schemas"]["AddProjectMemberRequest"],
): Promise<void> {
  await openapiRequest("/api/v1/platform/projects/{projectId}/members", "post", {
    pathParams: { projectId },
    body,
  });
}

export async function removeProjectMember(
  projectId: string,
  userId: string,
): Promise<void> {
  await openapiRequest("/api/v1/platform/projects/{projectId}/members/{userId}", "delete", {
    pathParams: { projectId, userId },
  });
}
