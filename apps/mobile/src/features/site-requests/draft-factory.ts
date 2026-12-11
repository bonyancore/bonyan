import type { DraftLine, SiteRequestDraft } from './draft';

export function cairoToday(now: Date = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Africa/Cairo',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(now);
}

export function defaultNeededByDate(now: Date = new Date()): string {
  return cairoToday(new Date(now.getTime() + 24 * 60 * 60 * 1000));
}

export function newDraftLine(key: string, neededByDate: string): DraftLine {
  return {
    key,
    materialId: null,
    itemDescription: '',
    quantity: '',
    unitCode: null,
    neededByDate,
    costCodeId: null,
    estimatedUnitPrice: '',
  };
}

export function newDraft(
  projectId: string,
  clientRequestId: string,
  idempotencyKey: string,
  neededByDate: string = defaultNeededByDate(),
): SiteRequestDraft {
  return {
    projectId,
    workPackageId: null,
    zoneId: null,
    neededByDate,
    priority: 'normal',
    notes: '',
    lines: [newDraftLine('line-1', neededByDate)],
    clientRequestId,
    idempotencyKey,
    phase: 'editing',
    createdRequestId: null,
    etag: null,
    updatedAt: Date.now(),
  };
}
