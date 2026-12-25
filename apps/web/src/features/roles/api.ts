import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";

export type CreateRoleRequest = components["schemas"]["CreateRoleRequest"];
export type UpdateRoleRequest = components["schemas"]["UpdateRoleRequest"];
export type SetRolePermissionsRequest = components["schemas"]["SetRolePermissionsRequest"];
export type SetRoleLimitsRequest = components["schemas"]["SetRoleLimitsRequest"];
export type AssignUserRolesRequest = components["schemas"]["AssignUserRolesRequest"];
export type RoleLimitInput = components["schemas"]["RoleLimitInput"];
export type RolePermissionGrantInput = components["schemas"]["RolePermissionGrantInput"];

export interface RoleSummary {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  description: string | null;
  kind: string;
  audience: string;
  isAssignable: boolean;
  createdAt?: string;
  updatedAt?: string;
  permissions?: RolePermissionDto[];
  limits?: RoleLimitDto[];
}

export interface RolePermissionDto {
  permissionCode: string;
  nameAr: string;
  nameEn: string;
  description: string;
  fieldScope: string;
  isSensitive: boolean;
  deprecatedAt?: string | null;
}

export interface RoleLimitDto {
  recordType: string;
  maxAmount: number;
  isUnlimited: boolean;
  currency: string;
}

export interface RoleDetail extends RoleSummary {
  permissions: RolePermissionDto[];
  limits: RoleLimitDto[];
}

export interface PermissionItem {
  id?: string;
  code: string;
  module: string;
  resource: string;
  action: string;
  nameAr: string;
  nameEn: string;
  description: string;
  isAmountLimited: boolean;
  isProjectScoped: boolean;
  isSensitive: boolean;
  minPlan: string;
  release: string;
}

export interface UserRoleAssignmentDto {
  roleId: string;
  roleCode: string;
  roleNameAr: string;
  roleNameEn: string;
  audience: string;
  validFrom: string | null;
  validTo: string | null;
  assignedAt: string;
  assignedBy: string | null;
}

export async function fetchRoles(signal?: AbortSignal): Promise<RoleSummary[]> {
  const res = await openapiRequest("/api/v1/platform/roles", "get", { signal });
  const raw = res.data as RoleSummary[] | { items?: RoleSummary[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function fetchRoleDetail(
  id: string,
  signal?: AbortSignal,
): Promise<RoleDetail> {
  const res = await openapiRequest("/api/v1/platform/roles/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as RoleDetail;
}

export async function fetchPermissionsCatalogue(
  signal?: AbortSignal,
): Promise<PermissionItem[]> {
  const res = await openapiRequest("/api/v1/platform/permissions", "get", {
    signal,
  });
  const raw = res.data as PermissionItem[] | { items?: PermissionItem[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function createRole(body: CreateRoleRequest): Promise<RoleSummary> {
  const res = await openapiRequest("/api/v1/platform/roles", "post", {
    body,
    idempotent: true,
  });
  return res.data as unknown as RoleSummary;
}

export async function updateRole(
  id: string,
  body: UpdateRoleRequest,
): Promise<RoleSummary> {
  const res = await openapiRequest("/api/v1/platform/roles/{id}", "patch", {
    pathParams: { id },
    body,
    idempotent: true,
  });
  return res.data as unknown as RoleSummary;
}

export async function deleteRole(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}", "delete", {
    pathParams: { id },
    idempotent: true,
  });
}

export async function setRolePermissions(
  id: string,
  body: SetRolePermissionsRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}/permissions", "put", {
    pathParams: { id },
    body,
    idempotent: true,
  });
}

export async function setRoleLimits(
  id: string,
  body: SetRoleLimitsRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/roles/{id}/limits", "put", {
    pathParams: { id },
    body,
    idempotent: true,
  });
}

export async function fetchUserRoles(
  userId: string,
  signal?: AbortSignal,
): Promise<UserRoleAssignmentDto[]> {
  const res = await openapiRequest("/api/v1/platform/users/{id}/roles", "get", {
    pathParams: { id: userId },
    signal,
  });
  const raw = res.data as unknown as
    | UserRoleAssignmentDto[]
    | { items?: UserRoleAssignmentDto[] }
    | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function assignUserRoles(
  userId: string,
  body: AssignUserRolesRequest,
): Promise<void> {
  await openapiRequest("/api/v1/platform/users/{id}/roles", "put", {
    pathParams: { id: userId },
    body,
    idempotent: true,
  });
}
