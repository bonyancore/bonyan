import { apiRequest } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";
import type {
  ApprovalBacklogRowDto,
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

export interface ApprovalBacklogFilter {
  projectId?: string;
  recordType?: string;
  isOverdue?: boolean;
}

export async function listApprovalBacklog(
  params?: ApprovalBacklogFilter,
  signal?: AbortSignal,
): Promise<ApprovalBacklogRowDto[]> {
  const res = await openapiRequest("/api/v1/reporting/approval-backlog", "get", {
    query: params,
    signal,
  });
  return (res.data as unknown as ApprovalBacklogRowDto[]) ?? [];
}

export interface ApprovalInboxItem {
  instanceId: string;
  recordType: string;
  recordId: string;
  projectId: string | null;
  amount: number;
  currency: string;
  requestedBy: string;
  requestedAt: string;
  rowVersion: number;
  approverIds: string[];
  status: string;
  policyCode: string;
  policyVersion: number;
  activeStepStatus: string | null;
}

export async function listApprovalInbox(
  signal?: AbortSignal,
): Promise<ApprovalInboxItem[]> {
  const res = await apiRequest<ApprovalInboxItem[] | { items?: ApprovalInboxItem[] }>(
    "/api/v1/platform/approvals/inbox",
    { signal },
  );
  const raw = res.data as unknown as ApprovalInboxItem[] | { items?: ApprovalInboxItem[] } | undefined;
  if (Array.isArray(raw)) {
    return raw;
  }
  return Array.isArray(raw?.items) ? raw.items : [];
}

export interface ApprovalDecisionItem {
  id: string;
  instanceId: string;
  actorId: string;
  action: string;
  comment: string | null;
  decidedAt: string;
}

export async function listApprovalDecisions(
  id: string,
  signal?: AbortSignal,
): Promise<ApprovalDecisionItem[]> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}/decisions", "get", {
    pathParams: { id },
    signal,
  });
  return (res.data as unknown as ApprovalDecisionItem[]) ?? [];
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
): Promise<ApprovalInstanceDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}/approve", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body,
  });
  return res.data as unknown as ApprovalInstanceDto;
}

export async function rejectApprovalInstance(
  id: string,
  rowVersion: number,
  body: ApprovalDecisionRequest,
): Promise<ApprovalInstanceDto> {
  const res = await openapiRequest("/api/v1/platform/approvals/instances/{id}/reject", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body,
  });
  return res.data as unknown as ApprovalInstanceDto;
}
