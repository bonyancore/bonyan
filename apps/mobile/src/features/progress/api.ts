import type { components } from '@contracts/openapi/v1';

import { apiRequest } from '@/core/api/client';
import { generateClientUuid } from '@/core/offline/outbox';

export type CreateProgressEntryInput = components['schemas']['CreateProgressEntryInput'];
export type StageProgressInput = components['schemas']['StageProgressInput'];

export interface StageProgressDto {
  stageId: string;
  weightPct: number;
  pctDone: number;
}

export interface ProgressEntryDto {
  id: string;
  entryNo: string;
  projectId: string;
  workPackageId: string;
  activityId: string;
  zoneId: string | null;
  entryDate: string;
  method: string;
  quantityDone: number | null;
  cumulativeQuantity: number | null;
  unitCode: string | null;
  reportedPct: number;
  verifiedQty: number | null;
  verifiedPct: number | null;
  status: string;
  enteredBy: string;
  verifiedBy: string | null;
  reason: string | null;
  version: number;
  rowVersion: number;
  stages?: StageProgressDto[] | null;
}

export async function listProgressEntries(
  projectId: string,
  signal?: AbortSignal,
): Promise<ProgressEntryDto[]> {
  const res = await apiRequest<ProgressEntryDto[]>('/api/v1/planning/progress-entries', {
    method: 'GET',
    query: { projectId },
    signal,
  });
  return res.data;
}

export async function createProgressEntry(
  input: CreateProgressEntryInput,
  idempotencyKey = generateClientUuid(),
): Promise<ProgressEntryDto> {
  const res = await apiRequest<ProgressEntryDto>('/api/v1/planning/progress-entries', {
    method: 'POST',
    body: input,
    idempotencyKey,
  });
  return res.data;
}
