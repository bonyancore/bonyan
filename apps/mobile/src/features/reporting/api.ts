import type { components } from '@contracts/openapi/v1';

import { apiRequest } from '@/core/api/client';

export type ProjectDashboardDto = components['schemas']['ProjectDashboardDto'];
export type ProjectCostDto = components['schemas']['ProjectCostDto'];
export type TradeScorecardRowDto = components['schemas']['TradeScorecardRowDto'];
export type TradeCostDto = components['schemas']['TradeCostDto'];
export type ExceptionDto = components['schemas']['ExceptionDto'];
export type ApprovalBacklogRowDto = components['schemas']['ApprovalBacklogRowDto'];

export function toNum(value: number | string | null | undefined): number | null {
  if (value === null || value === undefined) return null;
  const n = typeof value === 'number' ? value : Number(value);
  return Number.isFinite(n) ? n : null;
}

export async function fetchProjectDashboard(projectId: string, signal?: AbortSignal) {
  const res = await apiRequest<ProjectDashboardDto>(
    `/api/v1/reporting/projects/${encodeURIComponent(projectId)}/dashboard`,
    { method: 'GET', signal },
  );
  return res.data;
}

export async function fetchTradeScorecard(projectId: string, signal?: AbortSignal) {
  const res = await apiRequest<TradeScorecardRowDto[]>(
    `/api/v1/reporting/projects/${encodeURIComponent(projectId)}/trade-scorecard`,
    { method: 'GET', signal },
  );
  return res.data;
}

export async function fetchTradeScorecardRow(
  projectId: string,
  workPackageId: string,
  signal?: AbortSignal,
) {
  const res = await apiRequest<TradeScorecardRowDto>(
    `/api/v1/reporting/projects/${encodeURIComponent(projectId)}/trade-scorecard/${encodeURIComponent(workPackageId)}`,
    { method: 'GET', signal },
  );
  return res.data;
}

export async function fetchReportingExceptions(
  params: { projectId?: string | null; state?: string; severity?: string; limit?: number } = {},
  signal?: AbortSignal,
) {
  const res = await apiRequest<ExceptionDto[]>('/api/v1/reporting/exceptions', {
    method: 'GET',
    query: {
      projectId: params.projectId ?? undefined,
      state: params.state,
      severity: params.severity,
      limit: params.limit ?? 25,
    },
    signal,
  });
  return res.data;
}

export async function acknowledgeReportingException(id: string, rowVersion: number | string) {
  const res = await apiRequest<ExceptionDto>(
    `/api/v1/reporting/exceptions/${encodeURIComponent(id)}/acknowledge`,
    {
      method: 'POST',
      ifMatch: String(rowVersion),
    },
  );
  return res.data;
}

export async function fetchApprovalBacklog(
  params: { projectId?: string | null; approverUserId?: string | null } = {},
  signal?: AbortSignal,
) {
  const res = await apiRequest<ApprovalBacklogRowDto[]>('/api/v1/reporting/approval-backlog', {
    method: 'GET',
    query: {
      projectId: params.projectId ?? undefined,
      approverUserId: params.approverUserId ?? undefined,
    },
    signal,
  });
  return res.data;
}
