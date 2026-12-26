"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  cancelPurchaseRequest,
  createPurchaseRequest,
  getPurchaseRequest,
  listPurchaseRequests,
  submitPurchaseRequest,
  updatePurchaseRequest,
  type CreatePurchaseRequestBody,
  type UpdatePurchaseRequestBody,
} from "./api";
import { purchaseRequestKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
}

export function usePurchaseRequests(
  projectId: string | undefined,
  filters?: { status?: string; priority?: string; search?: string },
) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: purchaseRequestKeys.list(tenantId, projectId ?? "", filters),
    queryFn: ({ signal }) =>
      listPurchaseRequests(projectId!, { ...filters, pageSize: 50 }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function usePurchaseRequest(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: purchaseRequestKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getPurchaseRequest(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useCreatePurchaseRequest() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: (body: CreatePurchaseRequestBody) => createPurchaseRequest(body),
    onSuccess: (created) => {
      qc.setQueryData(purchaseRequestKeys.detail(tenantId, created.id), created);
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.details(tenantId) });
    },
  });
}

export function useUpdatePurchaseRequest() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: UpdatePurchaseRequestBody }) =>
      updatePurchaseRequest(id, body),
    onSuccess: (updated, { id }) => {
      qc.setQueryData(purchaseRequestKeys.detail(tenantId, id), updated);
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.details(tenantId) });
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.lists(tenantId) });
    },
  });
}

export function useSubmitPurchaseRequest() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: (id: string) => submitPurchaseRequest(id),
    onSuccess: (updated, id) => {
      qc.setQueryData(purchaseRequestKeys.detail(tenantId, id), updated);
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.detail(tenantId, id) });
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.approvalBacklog(tenantId) });
    },
  });
}

export function useCancelPurchaseRequest() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: ({ id, reason }: { id: string; reason: string }) =>
      cancelPurchaseRequest(id, reason),
    onSuccess: (updated, { id }) => {
      qc.setQueryData(purchaseRequestKeys.detail(tenantId, id), updated);
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.detail(tenantId, id) });
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.lists(tenantId) });
      qc.invalidateQueries({ queryKey: purchaseRequestKeys.approvalBacklog(tenantId) });
    },
  });
}
