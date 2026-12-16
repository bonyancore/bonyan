"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  addRfqInvitation,
  awardRfq,
  cancelRfq,
  captureRfqQuote,
  closeRfq,
  compareRfq,
  createRfq,
  extendRfqDeadline,
  freezeRfqComparison,
  getRfq,
  listRfqs,
  reopenRfq,
  reviseRfqQuote,
  sendRfq,
  type AddRfqInvitationBody,
  type AwardRfqBody,
  type CancelRfqBody,
  type CaptureRfqQuoteBody,
  type CreateRfqBody,
  type ExtendRfqDeadlineBody,
  type ReopenRfqBody,
} from "./api";
import { rfqKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
}

export function useRfqs(
  projectId: string | undefined,
  filters: { status?: string; page?: number; pageSize?: number } = {},
) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: rfqKeys.list(
      tenantId,
      projectId ?? "",
      filters.status,
      filters.page,
      filters.pageSize,
    ),
    queryFn: ({ signal }) => listRfqs(projectId!, filters, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useRfq(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: rfqKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getRfq(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

/** Live comparison (not frozen). The backend rejects when there are no current quotes. */
export function useRfqComparison(id: string | undefined, enabled = true) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: rfqKeys.comparison(tenantId, id ?? ""),
    queryFn: ({ signal }) => compareRfq(id!, signal),
    enabled: Boolean(tenantId && id && enabled),
    retry: false,
  });
}

function useApplyRfqUpdate(projectId: string | undefined) {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return (updated: { id: string; projectId: string }) => {
    qc.setQueryData(rfqKeys.detail(tenantId, updated.id), updated);
    qc.invalidateQueries({ queryKey: rfqKeys.detail(tenantId, updated.id) });
    qc.invalidateQueries({ queryKey: rfqKeys.comparison(tenantId, updated.id) });
    qc.invalidateQueries({
      queryKey: rfqKeys.lists(tenantId, projectId ?? updated.projectId),
    });
  };
}

export function useCreateRfq() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: (body: CreateRfqBody) => createRfq(body),
    onSuccess: (created) => {
      qc.setQueryData(rfqKeys.detail(tenantId, created.id), created);
      qc.invalidateQueries({ queryKey: rfqKeys.lists(tenantId, created.projectId) });
    },
  });
}

export function useAddRfqInvitation(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: AddRfqInvitationBody }) =>
      addRfqInvitation(id, body),
    onSuccess: apply,
  });
}

export function useSendRfq(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: (id: string) => sendRfq(id),
    onSuccess: apply,
  });
}

export function useCloseRfq(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: (id: string) => closeRfq(id),
    onSuccess: apply,
  });
}

export function useCancelRfq(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: CancelRfqBody }) => cancelRfq(id, body),
    onSuccess: apply,
  });
}

export function useCaptureRfqQuote(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      supplierId,
      body,
    }: {
      id: string;
      supplierId: string;
      body: CaptureRfqQuoteBody;
    }) => captureRfqQuote(id, supplierId, body),
    onSuccess: apply,
  });
}

export function useReviseRfqQuote(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      quoteId,
      body,
    }: {
      id: string;
      quoteId: string;
      body: CaptureRfqQuoteBody;
    }) => reviseRfqQuote(id, quoteId, body),
    onSuccess: apply,
  });
}

export function useFreezeRfqComparison(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: (id: string) => freezeRfqComparison(id),
    onSuccess: apply,
  });
}

export function useAwardRfq(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: AwardRfqBody }) => awardRfq(id, body),
    onSuccess: apply,
  });
}

export function useExtendRfqDeadline(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: ExtendRfqDeadlineBody }) =>
      extendRfqDeadline(id, body),
    onSuccess: apply,
  });
}

export function useReopenRfq(projectId: string | undefined) {
  const apply = useApplyRfqUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: ReopenRfqBody }) => reopenRfq(id, body),
    onSuccess: apply,
  });
}
