"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  assignUserRoles,
  createRole,
  deleteRole,
  fetchPermissionsCatalogue,
  fetchRoles,
  setRoleLimits,
  setRolePermissions,
  type AssignUserRolesRequest,
  type CreateRoleRequest,
  type SetRoleLimitsRequest,
  type SetRolePermissionsRequest,
} from "./api";

export const roleKeys = {
  all: ["roles"] as const,
  list: () => [...roleKeys.all, "list"] as const,
  permissions: () => [...roleKeys.all, "permissions"] as const,
};

export function useRolesList() {
  return useQuery({
    queryKey: roleKeys.list(),
    queryFn: fetchRoles,
  });
}

export function usePermissionsCatalogue() {
  return useQuery({
    queryKey: roleKeys.permissions(),
    queryFn: fetchPermissionsCatalogue,
  });
}

export function useCreateRole() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CreateRoleRequest) => createRole(body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: roleKeys.all });
    },
  });
}

export function useDeleteRole() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deleteRole(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: roleKeys.all });
    },
  });
}

export function useSetRolePermissions() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: SetRolePermissionsRequest }) =>
      setRolePermissions(id, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: roleKeys.all });
    },
  });
}

export function useSetRoleLimits() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: SetRoleLimitsRequest }) =>
      setRoleLimits(id, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: roleKeys.all });
    },
  });
}

export function useAssignUserRoles() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ userId, body }: { userId: string; body: AssignUserRolesRequest }) =>
      assignUserRoles(userId, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: roleKeys.all });
    },
  });
}
