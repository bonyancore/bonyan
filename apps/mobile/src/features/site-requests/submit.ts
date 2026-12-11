import { ApiError, NetworkError } from '@/core/api/client';

import { createSiteRequest, submitSiteRequest } from './api';
import { nextStep, type SiteRequestDraft } from './draft';
import type { CreateSiteRequestInput, SiteRequestDto } from './model';
import { parseAmount } from './validation';

export type SubmitOutcome =
  | { status: 'submitted'; request: SiteRequestDto; etag: string | null }
  | { status: 'created-not-submitted'; request: SiteRequestDto; etag: string | null; error: unknown }
  | { status: 'invalid'; reason: 'missing-work-package' | 'no-lines' | 'line-invalid' }
  | { status: 'failed'; error: unknown; retryable: boolean };

export type SubmitDeps = {
  create: typeof createSiteRequest;
  submit: typeof submitSiteRequest;
};

const defaultDeps: SubmitDeps = { create: createSiteRequest, submit: submitSiteRequest };

export function toCreateInput(draft: SiteRequestDraft, currency: string): CreateSiteRequestInput | null {
  if (!draft.workPackageId) return null;
  if (draft.lines.length === 0) return null;

  const lines = [];
  for (const line of draft.lines) {
    if (!line.costCodeId || !line.unitCode) return null;
    const quantity = Number(line.quantity);
    if (!Number.isFinite(quantity) || quantity <= 0) return null;
    const price = line.estimatedUnitPrice.trim() === '' ? null : parseAmount(line.estimatedUnitPrice);
    if (line.estimatedUnitPrice.trim() !== '' && price === null) return null;
    lines.push({
      costCodeId: line.costCodeId,
      materialId: line.materialId,
      itemDescription: line.materialId ? null : line.itemDescription.trim(),
      quantity,
      unitCode: line.unitCode,
      neededByDate: line.neededByDate,
      estimatedUnitPrice: price,
    });
  }

  return {
    projectId: draft.projectId,
    workPackageId: draft.workPackageId,
    activityId: null,
    zoneId: draft.zoneId,
    clientRequestId: draft.clientRequestId,
    neededByDate: draft.neededByDate,
    requestType: 'material',
    priority: draft.priority,
    currency,
    lines,
    notes: draft.notes.trim() ? draft.notes.trim() : null,
  };
}

function isRetryable(error: unknown): boolean {
  if (error instanceof NetworkError) return true;
  if (error instanceof ApiError) return error.status >= 500;
  return false;
}

function isDuplicate(error: unknown): boolean {
  return error instanceof ApiError && error.code === 'planning.site_request_duplicate';
}

export async function submitDraft(
  draft: SiteRequestDraft,
  currency: string,
  onProgress: (draft: SiteRequestDraft) => void,
  deps: SubmitDeps = defaultDeps,
): Promise<SubmitOutcome> {
  const step = nextStep(draft);

  if (step === 'done') {
    return { status: 'invalid', reason: 'line-invalid' };
  }

  let current = draft;

  if (step === 'create') {
    const input = toCreateInput(current, currency);
    if (!input) {
      return {
        status: 'invalid',
        reason: !current.workPackageId
          ? 'missing-work-package'
          : current.lines.length === 0
            ? 'no-lines'
            : 'line-invalid',
      };
    }

    try {
      const response = await deps.create(input, current.idempotencyKey);
      current = {
        ...current,
        phase: 'created',
        createdRequestId: response.data.id,
        etag: response.etag,
        updatedAt: Date.now(),
      };
      onProgress(current);
    } catch (error) {
      if (isDuplicate(error)) {
        return { status: 'failed', error, retryable: false };
      }
      return { status: 'failed', error, retryable: isRetryable(error) };
    }
  }

  if (!current.createdRequestId) {
    return { status: 'invalid', reason: 'line-invalid' };
  }

  if (!current.etag) {
    return {
      status: 'created-not-submitted',
      request: { id: current.createdRequestId } as SiteRequestDto,
      etag: null,
      error: new Error('The request was created but has no ETag to submit against.'),
    };
  }

  try {
    const response = await deps.submit(current.createdRequestId, current.etag);
    current = {
      ...current,
      phase: 'submitted',
      etag: response.etag ?? current.etag,
      updatedAt: Date.now(),
    };
    onProgress(current);
    return { status: 'submitted', request: response.data, etag: response.etag };
  } catch (error) {
    return {
      status: 'created-not-submitted',
      request: { id: current.createdRequestId } as SiteRequestDto,
      etag: current.etag,
      error,
    };
  }
}
