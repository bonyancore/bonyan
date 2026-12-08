"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createRole,
  deleteRole,
  fetchPermissionsCatalogue,
  fetchRoles,
  type CreateRoleRequest,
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
