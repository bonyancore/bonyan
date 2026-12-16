"use client";

import { useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "@/lib/api/client";
import {
  changeTenantPlan,
  confirmPlanDowngrade,
  createPlan,
  createTenant,
  fetchOperatorSession,
  getTenantDetail,
  listCatalog,
  listPlans,
  listTenants,
  retryTenantProvisioning,
  updatePlan,
  type ChangeTenantPlanRequest,
  type ChangeTenantPlanResponse,
  type CreateTenantResponse,
  type ConfirmPlanDowngradeRequest,
  type CreatePlanRequest,
  type CreateTenantRequest,
  type RetryProvisioningRequest,
  type UpdatePlanRequest,
} from "./api";

function newIdempotencyKey(): string {
  return typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

export function useOperatorKeys(operatorId: string | null | undefined) {
  const scope = operatorId ?? "anonymous";
  return {
    all: ["operator", scope] as const,
    session: ["operator", "session"] as const,
    tenants: ["operator", scope, "tenants"] as const,
    tenantDetail: (id: string) => ["operator", scope, "tenants", id] as const,
    plans: ["operator", scope, "plans"] as const,
    catalog: ["operator", scope, "catalog"] as const,
  };
}

export function useOperatorSession() {
  return useQuery({
    queryKey: ["operator", "session"],
    queryFn: ({ signal }) => fetchOperatorSession(signal),
    retry: false,
    staleTime: 30_000,
  });
}

export function useTenants(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useQuery({
    queryKey: keys.tenants,
    queryFn: ({ signal }) => listTenants(signal),
    enabled: Boolean(operatorId),
  });
}

export function useTenantDetail(
  operatorId: string | null | undefined,
  tenantId: string | null,
) {
  const keys = useOperatorKeys(operatorId);
  return useQuery({
    queryKey: keys.tenantDetail(tenantId ?? "none"),
    queryFn: ({ signal }) => getTenantDetail(tenantId!, signal),
    enabled: Boolean(operatorId) && Boolean(tenantId),
    refetchInterval: (query) =>
      query.state.data?.status.toLowerCase() === "provisioning" ? 4000 : false,
  });
}

export function usePlans(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useQuery({
    queryKey: keys.plans,
    queryFn: ({ signal }) => listPlans(signal),
    enabled: Boolean(operatorId),
  });
}

export function useCatalog(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useQuery({
    queryKey: keys.catalog,
    queryFn: ({ signal }) => listCatalog(signal),
    enabled: Boolean(operatorId),
  });
}

export function shouldDropIdempotencyKey(error: unknown): boolean {
  return error instanceof ApiError && error.status >= 400 && error.status < 500;
}

function useStableKeyMutation<TInput, TOutput>(
  fn: (input: TInput, idempotencyKey: string) => Promise<TOutput>,
  onSuccessInvalidate: (qc: ReturnType<typeof useQueryClient>) => void,
) {
  const qc = useQueryClient();
  const keyRef = useRef<string | null>(null);

  const mutation = useMutation({
    mutationFn: (input: TInput) => {
      if (!keyRef.current) {
        keyRef.current = newIdempotencyKey();
      }
      return fn(input, keyRef.current);
    },
    onSuccess: () => {
      keyRef.current = null;
      onSuccessInvalidate(qc);
    },
    onError: (err) => {
      if (shouldDropIdempotencyKey(err)) {
        keyRef.current = null;
      }
    },
  });

  return {
    ...mutation,
    resetIdempotencyKey: () => {
      keyRef.current = null;
    },
  };
}

export function useCreateTenant(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<CreateTenantRequest, CreateTenantResponse>(
    (body, key) => createTenant(body, key),
    (qc) => void qc.invalidateQueries({ queryKey: keys.tenants }),
  );
}

export function useRetryProvisioning(
  operatorId: string | null | undefined,
  tenantId: string,
) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<RetryProvisioningRequest, unknown>(
    (body, key) => retryTenantProvisioning(tenantId, body, key),
    (qc) => {
      void qc.invalidateQueries({ queryKey: keys.tenants });
      void qc.invalidateQueries({ queryKey: keys.tenantDetail(tenantId) });
    },
  );
}

export function useChangeTenantPlan(
  operatorId: string | null | undefined,
  tenantId: string,
) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<ChangeTenantPlanRequest, ChangeTenantPlanResponse>(
    (body, key) => changeTenantPlan(tenantId, body, key),
    (qc) => {
      void qc.invalidateQueries({ queryKey: keys.tenants });
      void qc.invalidateQueries({ queryKey: keys.tenantDetail(tenantId) });
    },
  );
}

export function useConfirmPlanDowngrade(
  operatorId: string | null | undefined,
  tenantId: string,
) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<ConfirmPlanDowngradeRequest, ChangeTenantPlanResponse>(
    (body, key) => confirmPlanDowngrade(tenantId, body, key),
    (qc) => {
      void qc.invalidateQueries({ queryKey: keys.tenants });
      void qc.invalidateQueries({ queryKey: keys.tenantDetail(tenantId) });
    },
  );
}

export function useCreatePlan(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<CreatePlanRequest, unknown>(
    (body, key) => createPlan(body, key),
    (qc) => void qc.invalidateQueries({ queryKey: keys.plans }),
  );
}

export function useUpdatePlan(operatorId: string | null | undefined) {
  const keys = useOperatorKeys(operatorId);
  return useStableKeyMutation<{ code: string; body: UpdatePlanRequest }, unknown>(
    ({ code, body }, key) => updatePlan(code, body, key),
    (qc) => void qc.invalidateQueries({ queryKey: keys.plans }),
  );
}
