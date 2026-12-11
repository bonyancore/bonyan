export type DraftPhase = 'editing' | 'created' | 'submitted';

export type DraftLine = {
  key: string;
  materialId: string | null;
  itemDescription: string;
  quantity: string;
  unitCode: string | null;
  neededByDate: string;
  costCodeId: string | null;
  estimatedUnitPrice: string;
};

export type SiteRequestDraft = {
  projectId: string;
  workPackageId: string | null;
  zoneId: string | null;
  neededByDate: string;
  priority: 'normal' | 'urgent';
  notes: string;
  lines: DraftLine[];
  clientRequestId: string;
  idempotencyKey: string;
  phase: DraftPhase;
  createdRequestId: string | null;
  etag: string | null;
  updatedAt: number;
};

export type DraftTransition =
  | { type: 'created'; requestId: string; etag: string | null }
  | { type: 'submitted'; etag: string | null }
  | { type: 'reset-created' };

export function nextPhase(draft: SiteRequestDraft, transition: DraftTransition): SiteRequestDraft {
  switch (transition.type) {
    case 'created':
      return {
        ...draft,
        phase: 'created',
        createdRequestId: transition.requestId,
        etag: transition.etag,
        updatedAt: Date.now(),
      };
    case 'submitted':
      return {
        ...draft,
        phase: 'submitted',
        etag: transition.etag ?? draft.etag,
        updatedAt: Date.now(),
      };
    case 'reset-created':
      return {
        ...draft,
        phase: 'editing',
        createdRequestId: null,
        etag: null,
        updatedAt: Date.now(),
      };
  }
}

export function shouldCreate(draft: SiteRequestDraft): boolean {
  return draft.phase === 'editing' || !draft.createdRequestId;
}

export function shouldSubmit(draft: SiteRequestDraft): boolean {
  return draft.phase === 'created' && Boolean(draft.createdRequestId);
}

export function alreadySubmitted(draft: SiteRequestDraft): boolean {
  return draft.phase === 'submitted';
}

export type SubmitStep = 'create' | 'submit' | 'done';

export function nextStep(draft: SiteRequestDraft): SubmitStep {
  if (alreadySubmitted(draft)) return 'done';
  if (shouldSubmit(draft)) return 'submit';
  return 'create';
}
