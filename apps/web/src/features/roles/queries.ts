"use client";

import { useMutation, useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { fetchMyPermissions } from "@/features/auth/api";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import {
  assignUserRoles,
  createRole,
  deleteRole,
  fetchPermissionsCatalogue,
  fetchRoleDetail,
  fetchRoles,
  fetchUserRoles,
  setRoleLimits,
  setRolePermissions,
  updateRole,
  type AssignUserRolesRequest,
  type CreateRoleRequest,
  type RoleDetail,
  type SetRoleLimitsRequest,
  type SetRolePermissionsRequest,
  type UpdateRoleRequest,
} from "./api";

export function useRoleKeys() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  return {
    all: tenantQueryKey(tenantId, "roles"),
    list: () => tenantQueryKey(tenantId, "roles", "list"),
    detail: (id: string) => tenantQueryKey(tenantId, "roles", "detail", id),
    permissions: () => tenantQueryKey(tenantId, "roles", "permissions-catalogue"),
    userRoles: (userId: string) =>
      tenantQueryKey(tenantId, "roles", "user-roles", userId),
  };
}

export function useRoles() {
  const keys = useRoleKeys();
  return useQuery({
    queryKey: keys.list(),
    queryFn: ({ signal }) => fetchRoles(signal),
    staleTime: 5 * 60 * 1000,
  });
}

export function useRoleDetailsMap(roleIds: readonly string[]) {
  const keys = useRoleKeys();
  const results = useQueries({
    queries: roleIds.map((id) => ({
      queryKey: keys.detail(id),
      queryFn: ({ signal }: { signal: AbortSignal }) => fetchRoleDetail(id, signal),
      staleTime: 5 * 60 * 1000,
      enabled: Boolean(id),
    })),
  });

  const map = new Map<string, RoleDetail>();
  for (const res of results) {
    if (res.data) {
      map.set(res.data.id, res.data);
    }
  }
  return map;
}

export function useRoleDetail(id: string | null) {
  const keys = useRoleKeys();
  return useQuery({
    queryKey: keys.detail(id ?? "none"),
    queryFn: ({ signal }) => fetchRoleDetail(id!, signal),
    enabled: Boolean(id),
    staleTime: 5 * 60 * 1000,
  });
}

export function usePermissionsCatalogue() {
  const keys = useRoleKeys();
  return useQuery({
    queryKey: keys.permissions(),
    queryFn: ({ signal }) => fetchPermissionsCatalogue(signal),
    staleTime: 10 * 60 * 1000,
  });
}

export function useCreateRole() {
  const qc = useQueryClient();
  const keys = useRoleKeys();
  return useMutation({
    mutationFn: (body: CreateRoleRequest) => createRole(body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("project-members"),
      });
    },
  });
}

export function useUpdateRole(roleId: string) {
  const qc = useQueryClient();
  const keys = useRoleKeys();
  return useMutation({
    mutationFn: (body: UpdateRoleRequest) => updateRole(roleId, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({ queryKey: keys.detail(roleId) });
    },
  });
}

export function useDeleteRole() {
  const qc = useQueryClient();
  const keys = useRoleKeys();
  return useMutation({
    mutationFn: (id: string) => deleteRole(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("project-members"),
      });
    },
  });
}

export function useSetRolePermissions(roleId: string) {
  const qc = useQueryClient();
  const keys = useRoleKeys();
  const { activeProjectId } = useActiveProject();
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);
  return useMutation({
    mutationFn: (body: SetRolePermissionsRequest) => setRolePermissions(roleId, body),
    onSuccess: async () => {
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("project-members"),
      });
      if (activeProjectId) {
        try {
          const perms = await fetchMyPermissions(activeProjectId);
          setProjectPermissions(perms);
        } catch {
          void 0;
        }
      }
    },
  });
}

export function useSetRoleLimits(roleId: string) {
  const qc = useQueryClient();
  const keys = useRoleKeys();
  const { activeProjectId } = useActiveProject();
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);
  return useMutation({
    mutationFn: (body: SetRoleLimitsRequest) => setRoleLimits(roleId, body),
    onSuccess: async () => {
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("project-members"),
      });
      if (activeProjectId) {
        try {
          const perms = await fetchMyPermissions(activeProjectId);
          setProjectPermissions(perms);
        } catch {
          void 0;
        }
      }
    },
  });
}

export function useUserRoles(userId: string | null) {
  const keys = useRoleKeys();
  return useQuery({
    queryKey: keys.userRoles(userId ?? "none"),
    queryFn: ({ signal }) => fetchUserRoles(userId!, signal),
    enabled: Boolean(userId),
  });
}

export function useAssignUserRoles(userId: string) {
  const currentUserId = useAuthStore((s) => s.user?.id ?? null);
  const qc = useQueryClient();
  const keys = useRoleKeys();
  const { activeProjectId } = useActiveProject();
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);
  return useMutation({
    mutationFn: (body: AssignUserRolesRequest) => assignUserRoles(userId, body),
    onSuccess: async () => {
      void qc.invalidateQueries({ queryKey: keys.userRoles(userId) });
      void qc.invalidateQueries({ queryKey: keys.all });
      void qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("project-members"),
      });
      if (userId === currentUserId && activeProjectId) {
        try {
          const perms = await fetchMyPermissions(activeProjectId);
          setProjectPermissions(perms);
        } catch {
          void 0;
        }
      }
    },
  });
}
