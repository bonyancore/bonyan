import type { DraftLine, SiteRequestDraft } from './draft';
import type { SiteRequestDto } from './model';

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
  ids: { clientRequestId: string; idempotencyKey: string },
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
    clientRequestId: ids.clientRequestId,
    idempotencyKey: ids.idempotencyKey,
    phase: 'editing',
    createdRequestId: null,
    etag: null,
    updatedAt: Date.now(),
  };
}

export function draftFromRequest(
  request: SiteRequestDto,
  ids: { clientRequestId: string; idempotencyKey: string },
  neededByDate: string = defaultNeededByDate(),
): SiteRequestDraft {
  return {
    projectId: request.projectId,
    workPackageId: request.workPackageId,
    zoneId: request.zoneId,
    neededByDate,
    priority: request.priority,
    notes: request.notes ?? '',
    lines: request.lines.map((line, index) => ({
      key: `line-${index + 1}`,
      materialId: line.materialId,
      itemDescription: line.itemDescription ?? '',
      quantity: String(line.quantity),
      unitCode: line.unitCode,
      neededByDate,
      costCodeId: line.costCodeId,
      estimatedUnitPrice:
        line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined
          ? ''
          : String(line.estimatedUnitPrice),
    })),
    clientRequestId: ids.clientRequestId,
    idempotencyKey: ids.idempotencyKey,
    phase: 'editing',
    createdRequestId: null,
    etag: null,
    updatedAt: Date.now(),
  };
}

export function addCairoDays(days: number, now: Date = new Date()): string {
  return cairoToday(new Date(now.getTime() + days * 24 * 60 * 60 * 1000));
}
