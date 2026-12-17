import type { components } from '@contracts/openapi/v1';

import { ApiError, apiRequest } from '@/core/api/client';
import { generateClientUuid } from '@/core/offline/outbox';

export type ScheduleDto = components['schemas']['ScheduleDto'];
export type ActivityDto = components['schemas']['ActivityDto'];
export type CreateSiteRequestInput = components['schemas']['CreateSiteRequestInput'];
export type SiteRequestLineInput = components['schemas']['SiteRequestLineInput'];

export interface WorkPackageStageDto {
  id: string;
  workPackageId: string;
  stageNo: number;
  name: string;
  weightPct: number;
}

export interface SiteRequestLineDto {
  id: string;
  lineNo: number;
  costCodeId: string;
  materialId: string | null;
  itemDescription: string | null;
  quantity: number;
  unitCode: string;
  neededByDate: string;
  estimatedUnitPrice?: number | null;
}

export interface SiteRequestDto {
  id: string;
  requestNo: string;
  projectId: string;
  workPackageId: string;
  activityId: string | null;
  zoneId: string | null;
  clientRequestId: string;
  requestedBy: string;
  confirmedBy: string | null;
  neededByDate: string;
  requestType: string;
  priority: string;
  currency: string;
  status: string;
  decisionNote: string | null;
  notes: string | null;
  lines: SiteRequestLineDto[];
  rowVersion: number;
}

export async function fetchProjectSchedule(
  projectId: string,
  signal?: AbortSignal,
): Promise<ScheduleDto | null> {
  try {
    const res = await apiRequest<ScheduleDto>(
      `/api/v1/planning/projects/${encodeURIComponent(projectId)}/schedule`,
      { method: 'GET', signal },
    );
    return res.data;
  } catch (err) {
    if (err instanceof ApiError && err.status === 404) {
      return null;
    }
    throw err;
  }
}

export async function fetchWorkPackageStages(
  projectId: string,
  workPackageId: string,
  signal?: AbortSignal,
): Promise<WorkPackageStageDto[]> {
  const res = await apiRequest<WorkPackageStageDto[]>(
    `/api/v1/planning/work-packages/${encodeURIComponent(workPackageId)}/stages`,
    {
      method: 'GET',
      query: { projectId },
      signal,
    },
  );
  return res.data;
}

export async function listSiteRequests(
  projectId: string,
  signal?: AbortSignal,
): Promise<SiteRequestDto[]> {
  const res = await apiRequest<SiteRequestDto[]>('/api/v1/planning/site-requests', {
    method: 'GET',
    query: { projectId },
    signal,
  });
  return res.data;
}

export async function createAndSubmitSiteRequest(
  input: CreateSiteRequestInput,
  idempotencyKey = generateClientUuid(),
): Promise<SiteRequestDto> {
  const createdRes = await apiRequest<SiteRequestDto>('/api/v1/planning/site-requests', {
    method: 'POST',
    body: input,
    idempotencyKey,
  });

  const versionTag = createdRes.etag ?? String(createdRes.data.rowVersion);
  const submittedRes = await apiRequest<SiteRequestDto>(
    `/api/v1/planning/site-requests/${encodeURIComponent(createdRes.data.id)}/submit`,
    {
      method: 'POST',
      ifMatch: versionTag,
      idempotencyKey: `${idempotencyKey}-submit`,
    },
  );
  return submittedRes.data ?? createdRes.data;
}
