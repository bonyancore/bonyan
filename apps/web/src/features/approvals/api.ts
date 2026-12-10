import { openapiRequest } from "@/lib/api/openapi";
import type {
  ApprovalDecisionRequest,
  ApprovalInstanceDto,
  ApprovalPolicyDto,
  ApprovalSimulationRequest,
  ApprovalSimulationResponse,
  CreateApprovalPolicyRequest,
} from "./types";

export async function listApprovalPolicies(
  signal?: AbortSignal,
): Promise<ApprovalPolicyDto[]> {
  const res = await openapiRequest("/api/v1/platform/approvals/policies", "get", {
    signal,
  });
  const raw = res.data as unknown as { items?: ApprovalPolicyDto[] } | ApprovalPolicyDto[] | undefined;
  if (Array.isArray(raw)) {
    return raw;
  }
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function createApprovalPolicy(
  body: CreateApprovalPolicyRequest,
  idempotencyKey: string,
): Promise<ApprovalPolicyDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/policies", "post", {
    body,
    idempotent: idempotencyKey,
  });
  return res.data as unknown as ApprovalPolicyDto;
}

export async function simulateApprovalPolicy(
  body: ApprovalSimulationRequest,
): Promise<ApprovalSimulationResponse> {
  const res = await openapiRequest("/api/v1/platform/approvals/policies/simulate", "post", {
    body,
  });
  return res.data as unknown as ApprovalSimulationResponse;
}

export async function getApprovalInstance(
  id: string,
  signal?: AbortSignal,
): Promise<ApprovalInstanceDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as ApprovalInstanceDto;
}

export async function approveApprovalInstance(
  id: string,
  rowVersion: number,
  body: ApprovalDecisionRequest,
  idempotencyKey: string,
): Promise<ApprovalInstanceDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}/approve", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body,
    idempotent: idempotencyKey,
  });
  return res.data as unknown as ApprovalInstanceDto;
}

export async function rejectApprovalInstance(
  id: string,
  rowVersion: number,
  body: ApprovalDecisionRequest,
  idempotencyKey: string,
): Promise<ApprovalInstanceDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}/reject", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body,
    idempotent: idempotencyKey,
  });
  return res.data as unknown as ApprovalInstanceDto;
}
