import type { ApprovalInstanceDto } from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export async function fetchApprovalInstance(
  id: string,
  signal?: AbortSignal,
): Promise<ApprovalInstanceDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/approvals/instances/{id}',
    'get',
    ApprovalInstanceDto
  >('/api/v1/platform/approvals/instances/{id}', 'get', {
    pathParams: { id },
    signal,
  });
  return data;
}

export async function approveApprovalInstance(
  id: string,
  rowVersion: number,
  comment?: string | null,
): Promise<ApprovalInstanceDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/approvals/instances/{id}/approve',
    'post',
    ApprovalInstanceDto
  >('/api/v1/platform/approvals/instances/{id}/approve', 'post', {
    pathParams: { id },
    ifMatch: `"${rowVersion}"`,
    body: { comment: comment ?? null },
  });
  return data;
}

export async function rejectApprovalInstance(
  id: string,
  rowVersion: number,
  comment: string,
): Promise<ApprovalInstanceDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/approvals/instances/{id}/reject',
    'post',
    ApprovalInstanceDto
  >('/api/v1/platform/approvals/instances/{id}/reject', 'post', {
    pathParams: { id },
    ifMatch: `"${rowVersion}"`,
    body: { comment },
  });
  return data;
}
