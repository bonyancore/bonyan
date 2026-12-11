import { apiRequest, type ApiResponse } from '@/core/api/client';

import type { CreateSiteRequestInput, SiteRequestDto } from './model';

const BASE = '/api/v1/planning/site-requests';

export function createSiteRequest(
  body: CreateSiteRequestInput,
  idempotencyKey: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequestDto>> {
  return apiRequest<SiteRequestDto>(BASE, {
    method: 'POST',
    body,
    idempotencyKey,
    signal,
  });
}

export function getSiteRequest(
  id: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequestDto>> {
  return apiRequest<SiteRequestDto>(`${BASE}/${encodeURIComponent(id)}`, { signal });
}

export function listSiteRequests(
  projectId: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequestDto[]>> {
  return apiRequest<SiteRequestDto[]>(BASE, { query: { projectId }, signal });
}

export function submitSiteRequest(
  id: string,
  etag: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequestDto>> {
  return apiRequest<SiteRequestDto>(`${BASE}/${encodeURIComponent(id)}/submit`, {
    method: 'POST',
    ifMatch: etag,
    signal,
  });
}

export function cancelSiteRequest(
  id: string,
  etag: string,
  reason: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequestDto>> {
  return apiRequest<SiteRequestDto>(`${BASE}/${encodeURIComponent(id)}/cancel`, {
    method: 'POST',
    ifMatch: etag,
    body: { reason },
    signal,
  });
}
