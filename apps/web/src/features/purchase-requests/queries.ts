"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  createPurchaseRequest,
  getPurchaseRequest,
  submitPurchaseRequest,
  type CreatePurchaseRequestBody,
} from "./api";
import { purchaseRequestKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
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
