import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  acknowledgePurchaseOrder,
  cancelPurchaseOrder,
  createPurchaseOrder,
  createPurchaseOrderAmendment,
  getPurchaseOrder,
  issuePurchaseOrder,
  listPurchaseOrders,
  listSuppliers,
  replacePurchaseOrderAmendment,
  replacePurchaseOrderDraft,
  shortClosePurchaseOrder,
  submitPurchaseOrder,
  type CancelPurchaseOrderBody,
  type CreatePurchaseOrderAmendmentBody,
  type CreatePurchaseOrderBody,
  type ReplacePurchaseOrderAmendmentBody,
  type ReplacePurchaseOrderDraftBody,
  type ShortClosePurchaseOrderBody,
} from "./api";
import { purchaseOrderKeys, supplierKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
}

export function usePurchaseOrders(
  projectId: string | undefined,
  params?: { status?: string; page?: number; pageSize?: number },
) {
  const tenantId = useTenantId();
  const status = params?.status;
  const page = params?.page ?? 1;
  const pageSize = params?.pageSize ?? 25;
  return useQuery({
    queryKey: purchaseOrderKeys.list(tenantId, projectId ?? "", status, page, pageSize),
    queryFn: ({ signal }) =>
      listPurchaseOrders(projectId!, { status, page, pageSize }, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function usePurchaseOrder(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: purchaseOrderKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getPurchaseOrder(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useSuppliers(status?: string, q?: string) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: supplierKeys.list(tenantId, status, q),
    queryFn: ({ signal }) => listSuppliers(status, q, signal),
    enabled: Boolean(tenantId),
  });
}

function useInvalidatePurchaseOrders(projectId: string) {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return () => {
    qc.invalidateQueries({ queryKey: purchaseOrderKeys.lists(tenantId) });
    qc.invalidateQueries({ queryKey: purchaseOrderKeys.details(tenantId) });
    qc.invalidateQueries({ queryKey: purchaseOrderKeys.list(tenantId, projectId) });
  };
}

export function useCreatePurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: (body: CreatePurchaseOrderBody) => createPurchaseOrder(body),
    onSuccess: invalidate,
  });
}

export function useSubmitPurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => submitPurchaseOrder(id, ifMatch),
    onSuccess: invalidate,
  });
}

export function useIssuePurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => issuePurchaseOrder(id, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCancelPurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: CancelPurchaseOrderBody; ifMatch: string }) =>
      cancelPurchaseOrder(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCreatePurchaseOrderAmendment(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: CreatePurchaseOrderAmendmentBody;
      ifMatch: string;
    }) => createPurchaseOrderAmendment(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReplacePurchaseOrderAmendment(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: ReplacePurchaseOrderAmendmentBody;
      ifMatch: string;
    }) => replacePurchaseOrderAmendment(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReplacePurchaseOrderDraft(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: ReplacePurchaseOrderDraftBody;
      ifMatch: string;
    }) => replacePurchaseOrderDraft(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useAcknowledgePurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: (id: string) => acknowledgePurchaseOrder(id),
    onSuccess: invalidate,
  });
}

export function useShortClosePurchaseOrder(projectId: string) {
  const invalidate = useInvalidatePurchaseOrders(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: ShortClosePurchaseOrderBody;
      ifMatch: string;
    }) => shortClosePurchaseOrder(id, body, ifMatch),
    onSuccess: invalidate,
  });
}
