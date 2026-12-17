import type { components } from '@contracts/openapi/v1';

import { apiRequest } from '@/core/api/client';
import { generateClientUuid } from '@/core/offline/outbox';

export type CreateDailyReportRequest = components['schemas']['CreateDailyReportRequest'];
export type EditDailyReportRequest = components['schemas']['EditDailyReportRequest'];

export interface DailyReportDto {
  id: string;
  reportNo: string;
  projectId: string;
  reportDate: string;
  authorId: string;
  weather: string | null;
  manpowerTotal: number;
  workStopped: boolean;
  summaryNote: string | null;
  reviewNote: string | null;
  status: string;
  isLate: boolean;
  submittedAt: string | null;
  reviewedBy: string | null;
  rowVersion: number;
}

export async function listDailyReports(
  projectId: string,
  signal?: AbortSignal,
): Promise<DailyReportDto[]> {
  const res = await apiRequest<DailyReportDto[]>('/api/v1/planning/daily-reports', {
    method: 'GET',
    query: { projectId },
    signal,
  });
  return res.data;
}

export async function getDailyReport(id: string, signal?: AbortSignal) {
  return apiRequest<DailyReportDto>(
    `/api/v1/planning/daily-reports/${encodeURIComponent(id)}`,
    { method: 'GET', signal },
  );
}

export async function createEditAndSubmitDailyReport(params: {
  projectId: string;
  reportDate: string;
  details: EditDailyReportRequest;
  submitNow: boolean;
  idempotencyKey?: string;
  onCreated?: (reportId: string) => Promise<void>;
}): Promise<DailyReportDto> {
  const key = params.idempotencyKey ?? generateClientUuid();

  const created = await apiRequest<DailyReportDto>('/api/v1/planning/daily-reports', {
    method: 'POST',
    body: {
      projectId: params.projectId,
      reportDate: params.reportDate,
    } satisfies CreateDailyReportRequest,
    idempotencyKey: key,
  });

  const firstIfMatch = created.etag ?? String(created.data.rowVersion);
  const edited = await apiRequest<DailyReportDto>(
    `/api/v1/planning/daily-reports/${encodeURIComponent(created.data.id)}`,
    {
      method: 'PATCH',
      body: params.details,
      ifMatch: firstIfMatch,
    },
  );

  if (params.onCreated) {
    await params.onCreated(edited.data.id);
  }

  if (!params.submitNow) {
    return edited.data;
  }

  const secondIfMatch = edited.etag ?? String(edited.data.rowVersion);
  const submitted = await apiRequest<DailyReportDto>(
    `/api/v1/planning/daily-reports/${encodeURIComponent(edited.data.id)}/submit`,
    {
      method: 'POST',
      ifMatch: secondIfMatch,
    },
  );
  return submitted.data ?? edited.data;
}
