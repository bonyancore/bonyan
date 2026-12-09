"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createOperatorPlan,
  createOperatorTenant,
  fetchOperatorCatalog,
  fetchOperatorPlans,
  fetchOperatorTenantDetail,
  fetchOperatorTenants,
  operatorLogin,
  retryTenantProvisioning,
  updateOperatorPlan,
  type OperatorLoginRequest,
  type ProvisionTenantRequest,
} from "./api";

export const operatorKeys = {
  all: ["operator"] as const,
  tenants: () => [...operatorKeys.all, "tenants"] as const,
  tenantDetail: (id: string) => [...operatorKeys.all, "tenant", id] as const,
  plans: () => [...operatorKeys.all, "plans"] as const,
  catalog: () => [...operatorKeys.all, "catalog"] as const,
};

export function useOperatorLogin() {
  return useMutation({
    mutationFn: (body: OperatorLoginRequest) => operatorLogin(body),
  });
}

export function useOperatorTenants(operatorToken: string | null) {
  return useQuery({
    queryKey: operatorKeys.tenants(),
    queryFn: () => fetchOperatorTenants(operatorToken!),
    enabled: Boolean(operatorToken),
  });
}

export function useOperatorPlans(operatorToken: string | null) {
  return useQuery({
    queryKey: operatorKeys.plans(),
    queryFn: () => fetchOperatorPlans(operatorToken!),
    enabled: Boolean(operatorToken),
  });
}

export function useCreateOperatorTenant(operatorToken: string | null) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: ProvisionTenantRequest) =>
      createOperatorTenant(operatorToken!, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: operatorKeys.tenants() });
    },
  });
}

export function useRetryTenantProvisioning(operatorToken: string | null) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => retryTenantProvisioning(operatorToken!, id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: operatorKeys.tenants() });
    },
  });
}

export function useOperatorTenantDetail(operatorToken: string | null, id: string | null) {
  return useQuery({
    queryKey: operatorKeys.tenantDetail(id ?? ""),
    queryFn: () => fetchOperatorTenantDetail(operatorToken!, id!),
    enabled: Boolean(operatorToken && id),
  });
}

export function useOperatorCatalog(operatorToken: string | null) {
  return useQuery({
    queryKey: operatorKeys.catalog(),
    queryFn: () => fetchOperatorCatalog(operatorToken!),
    enabled: Boolean(operatorToken),
  });
}

export function useCreateOperatorPlan(operatorToken: string | null) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: Record<string, unknown>) =>
      createOperatorPlan(operatorToken!, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: operatorKeys.plans() });
    },
  });
}

export function useUpdateOperatorPlan(operatorToken: string | null) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ code, body }: { code: string; body: Record<string, unknown> }) =>
      updateOperatorPlan(operatorToken!, code, body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: operatorKeys.plans() });
    },
  });
}
