import type { components } from '@contracts/openapi/v1';

import { apiRequest } from '@/core/api/client';

export type ApprovalDecisionRequest = components['schemas']['ApprovalDecisionRequest'];

export interface ApprovalInstanceDto {
  id: string;
  recordType: string;
  recordId: string;
  projectId: string | null;
  amount: number;
  currency: string;
  status: string;
  requestedBy: string;
  policyCode: string;
  policyVersion: number;
  rowVersion: number;
  requestedAt: string;
  approverIds: string[];
  activeStepStatus: string | null;
}

export interface ApprovalInstanceWithEtag {
  instance: ApprovalInstanceDto;
  ifMatchToken: string;
}

export async function getApprovalInstance(
  id: string,
  signal?: AbortSignal,
): Promise<ApprovalInstanceWithEtag> {
  const res = await apiRequest<ApprovalInstanceDto>(
    `/api/v1/platform/approvals/instances/${encodeURIComponent(id)}`,
    { method: 'GET', signal },
  );
  return {
    instance: res.data,
    ifMatchToken: res.etag ?? String(res.data.rowVersion),
  };
}

export async function approveInstance(
  id: string,
  ifMatchToken: string,
  comment?: string | null,
): Promise<ApprovalInstanceDto> {
  const body: ApprovalDecisionRequest = {
    comment: comment?.trim() ? comment.trim() : null,
  };
  const res = await apiRequest<ApprovalInstanceDto>(
    `/api/v1/platform/approvals/instances/${encodeURIComponent(id)}/approve`,
    {
      method: 'POST',
      ifMatch: ifMatchToken,
      body,
    },
  );
  return res.data;
}

export async function rejectInstance(
  id: string,
  ifMatchToken: string,
  comment: string,
): Promise<ApprovalInstanceDto> {
  const body: ApprovalDecisionRequest = {
    comment: comment.trim(),
  };
  const res = await apiRequest<ApprovalInstanceDto>(
    `/api/v1/platform/approvals/instances/${encodeURIComponent(id)}/reject`,
    {
      method: 'POST',
      ifMatch: ifMatchToken,
      body,
    },
  );
  return res.data;
}
