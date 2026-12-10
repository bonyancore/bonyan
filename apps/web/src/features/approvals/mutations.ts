"use client";

import { useRef } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import {
  approveApprovalInstance,
  createApprovalPolicy,
  rejectApprovalInstance,
  simulateApprovalPolicy,
} from "./api";
import type {
  ApprovalSimulationRequest,
  CreateApprovalPolicyRequest,
} from "./types";

function newKey(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
}

export function useCreateApprovalPolicy() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const queryClient = useQueryClient();
  const idempotencyKeyRef = useRef<string>(newKey());

  const mutation = useMutation({
    mutationFn: (body: CreateApprovalPolicyRequest) =>
      createApprovalPolicy(body, idempotencyKeyRef.current),
    onSuccess: () => {
      idempotencyKeyRef.current = newKey();
      queryClient.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "approvals", "policies"),
      });
    },
  });

  return {
    ...mutation,
    resetIdempotencyKey: () => {
      idempotencyKeyRef.current = newKey();
    },
  };
}

export function useSimulateApprovalPolicy() {
  return useMutation({
    mutationFn: (body: ApprovalSimulationRequest) => simulateApprovalPolicy(body),
  });
}

export function useDecideApproval(instanceId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const queryClient = useQueryClient();
  const idempotencyKeyRef = useRef<string>(newKey());

  const mutation = useMutation({
    mutationFn: async (input: {
      decision: "approve" | "reject";
      rowVersion: number;
      comment?: string;
    }) => {
      if (input.decision === "approve") {
        return approveApprovalInstance(
          instanceId,
          input.rowVersion,
          { comment: input.comment ?? null },
          idempotencyKeyRef.current,
        );
      }
      return rejectApprovalInstance(
        instanceId,
        input.rowVersion,
        { comment: input.comment ?? null },
        idempotencyKeyRef.current,
      );
    },
    onSuccess: (updated) => {
      idempotencyKeyRef.current = newKey();
      queryClient.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "approvals", "instance", instanceId),
      });
      queryClient.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "notifications", "unread-count"),
      });
      if (updated?.recordType && updated?.recordId) {
        queryClient.invalidateQueries({
          queryKey: tenantQueryKey(tenantId, updated.recordType, updated.recordId),
        });
      }
    },
  });

  return {
    ...mutation,
    resetIdempotencyKey: () => {
      idempotencyKeyRef.current = newKey();
    },
  };
}
