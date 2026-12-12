import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { ApiError, NetworkError } from '@/core/api/client';

import type { SiteRequestDraft } from '@/features/site-requests/draft';
import { nextStep, nextPhase, shouldCreate, shouldSubmit } from '@/features/site-requests/draft';
import { newDraft, newDraftLine } from '@/features/site-requests/draft-factory';
import type { SiteRequestDto } from '@/features/site-requests/model';
import { submitDraft, toCreateInput, type SubmitDeps } from '@/features/site-requests/submit';

const PROJECT = '11111111-1111-1111-1111-111111111111';
const WP = '22222222-2222-2222-2222-222222222222';
const COST = '33333333-3333-3333-3333-333333333333';

function readyDraft(): SiteRequestDraft {
  const draft = newDraft(
    PROJECT,
    {
      clientRequestId: '44444444-4444-4444-4444-444444444444',
      idempotencyKey: 'idem-key-00000001',
    },
    '2026-12-20',
  );
  return {
    ...draft,
    workPackageId: WP,
    lines: [
      {
        ...newDraftLine('line-1', '2026-12-20'),
        itemDescription: 'Cement bags',
        quantity: '12',
        unitCode: 'BAG',
        costCodeId: COST,
        estimatedUnitPrice: '45.5',
      },
    ],
  };
}

function dto(id: string, status: SiteRequestDto['status'] = 'draft'): SiteRequestDto {
  return {
    id,
    requestNo: 'PLN_SR-0001',
    projectId: PROJECT,
    workPackageId: WP,
    activityId: null,
    zoneId: null,
    clientRequestId: '44444444-4444-4444-4444-444444444444',
    requestedBy: 'u1',
    confirmedBy: null,
    neededByDate: '2026-12-20',
    requestType: 'material',
    priority: 'normal',
    currency: 'EGP',
    status,
    decisionNote: null,
    notes: null,
    lines: [],
    rowVersion: 1,
  };
}

describe('draft phase machine', () => {
  it('starts editing and asks for a create', () => {
    const draft = readyDraft();
    assert.equal(draft.phase, 'editing');
    assert.equal(shouldCreate(draft), true);
    assert.equal(shouldSubmit(draft), false);
    assert.equal(nextStep(draft), 'create');
  });

  it('moves to created and then asks for a submit', () => {
    const created = nextPhase(readyDraft(), { type: 'created', requestId: 'req-1', etag: 'W/"1"' });
    assert.equal(created.phase, 'created');
    assert.equal(created.createdRequestId, 'req-1');
    assert.equal(shouldCreate(created), false);
    assert.equal(nextStep(created), 'submit');
  });

  it('moves to submitted and then does nothing more', () => {
    const created = nextPhase(readyDraft(), { type: 'created', requestId: 'req-1', etag: 'W/"1"' });
    const submitted = nextPhase(created, { type: 'submitted', etag: 'W/"2"' });
    assert.equal(submitted.phase, 'submitted');
    assert.equal(nextStep(submitted), 'done');
    assert.equal(submitted.etag, 'W/"2"');
  });

  it('keeps the clientRequestId and idempotency key across every transition', () => {
    const draft = readyDraft();
    const created = nextPhase(draft, { type: 'created', requestId: 'req-1', etag: 'W/"1"' });
    const submitted = nextPhase(created, { type: 'submitted', etag: 'W/"2"' });
    assert.equal(created.clientRequestId, draft.clientRequestId);
    assert.equal(created.idempotencyKey, draft.idempotencyKey);
    assert.equal(submitted.clientRequestId, draft.clientRequestId);
    assert.equal(submitted.idempotencyKey, draft.idempotencyKey);
  });
});

describe('toCreateInput', () => {
  it('maps a ready draft to the server contract', () => {
    const input = toCreateInput(readyDraft(), 'EGP');
    assert.ok(input);
    assert.equal(input.projectId, PROJECT);
    assert.equal(input.workPackageId, WP);
    assert.equal(input.requestType, 'material');
    assert.equal(input.currency, 'EGP');
    assert.equal(input.lines.length, 1);
    assert.equal(input.lines[0].quantity, 12);
    assert.equal(input.lines[0].estimatedUnitPrice, 45.5);
    assert.equal(input.lines[0].itemDescription, 'Cement bags');
    assert.equal(input.lines[0].materialId, null);
  });

  it('refuses a draft with no work package', () => {
    assert.equal(toCreateInput({ ...readyDraft(), workPackageId: null }, 'EGP'), null);
  });

  it('refuses a line with no cost code', () => {
    const draft = readyDraft();
    draft.lines[0].costCodeId = null;
    assert.equal(toCreateInput(draft, 'EGP'), null);
  });

  it('sends null when the requester left the price blank', () => {
    const draft = readyDraft();
    draft.lines[0].estimatedUnitPrice = '';
    const input = toCreateInput(draft, 'EGP');
    assert.ok(input);
    assert.equal(input.lines[0].estimatedUnitPrice, null);
  });

  it('never sends a zero price', () => {
    const draft = readyDraft();
    draft.lines[0].estimatedUnitPrice = '0';
    assert.equal(toCreateInput(draft, 'EGP'), null);
  });

  it('drops the description when a material is chosen', () => {
    const draft = readyDraft();
    draft.lines[0].materialId = 'mat-1';
    const input = toCreateInput(draft, 'EGP');
    assert.ok(input);
    assert.equal(input.lines[0].materialId, 'mat-1');
    assert.equal(input.lines[0].itemDescription, null);
  });
});

describe('submitDraft never creates two records', () => {
  it('creates once and submits once on the happy path', async () => {
    const calls: string[] = [];
    const deps: SubmitDeps = {
      create: async (_body, key) => {
        calls.push(`create:${key}`);
        return { data: dto('req-1'), etag: 'W/"1"' };
      },
      submit: async (id, etag) => {
        calls.push(`submit:${id}:${etag}`);
        return { data: dto(id, 'submitted'), etag: 'W/"2"' };
      },
    };

    const outcome = await submitDraft(readyDraft(), 'EGP', () => {}, deps);
    assert.equal(outcome.status, 'submitted');
    assert.deepEqual(calls, [
      'create:idem-key-00000001',
      'submit:req-1:W/"1"',
    ]);
  });

  it('resumes at submit when the draft was already created', async () => {
    const calls: string[] = [];
    const deps: SubmitDeps = {
      create: async () => {
        calls.push('create');
        return { data: dto('req-1'), etag: 'W/"1"' };
      },
      submit: async (id, etag) => {
        calls.push(`submit:${id}:${etag}`);
        return { data: dto(id, 'submitted'), etag: 'W/"2"' };
      },
    };

    const created = nextPhase(readyDraft(), { type: 'created', requestId: 'req-1', etag: 'W/"1"' });
    const outcome = await submitDraft(created, 'EGP', () => {}, deps);

    assert.equal(outcome.status, 'submitted');
    assert.deepEqual(calls, ['submit:req-1:W/"1"']);
  });

  it('does not create again when a double tap re-enters after create succeeded', async () => {
    let createCount = 0;
    let submitCount = 0;
    const deps: SubmitDeps = {
      create: async () => {
        createCount += 1;
        return { data: dto('req-1'), etag: 'W/"1"' };
      },
      submit: async (id) => {
        submitCount += 1;
        return { data: dto(id, 'submitted'), etag: 'W/"2"' };
      },
    };

    let draft = readyDraft();
    const first = await submitDraft(draft, 'EGP', (next) => {
      draft = next;
    }, deps);
    assert.equal(first.status, 'submitted');

    const second = await submitDraft(draft, 'EGP', () => {}, deps);

    assert.equal(createCount, 1);
    assert.equal(submitCount, 1);
    assert.equal(second.status, 'invalid');
  });

  it('reuses one idempotency key across retries of the same draft', async () => {
    const keys: string[] = [];
    let attempt = 0;
    const deps: SubmitDeps = {
      create: async (_body, key) => {
        keys.push(key);
        attempt += 1;
        if (attempt === 1) throw new NetworkError('offline', {});
        return { data: dto('req-1'), etag: 'W/"1"' };
      },
      submit: async (id) => ({ data: dto(id, 'submitted'), etag: 'W/"2"' }),
    };

    const draft = readyDraft();
    const first = await submitDraft(draft, 'EGP', () => {}, deps);
    assert.equal(first.status, 'failed');
    assert.equal(first.status === 'failed' && first.retryable, true);

    const second = await submitDraft(draft, 'EGP', () => {}, deps);
    assert.equal(second.status, 'submitted');
    assert.equal(keys.length, 2);
    assert.equal(keys[0], keys[1]);
  });

  it('reports created-not-submitted when submit fails after a successful create', async () => {
    const deps: SubmitDeps = {
      create: async () => ({ data: dto('req-1'), etag: 'W/"1"' }),
      submit: async () => {
        throw new NetworkError('offline', {});
      },
    };

    let draft = readyDraft();
    const outcome = await submitDraft(draft, 'EGP', (next) => {
      draft = next;
    }, deps);

    assert.equal(outcome.status, 'created-not-submitted');
    assert.equal(draft.phase, 'created');
    assert.equal(draft.createdRequestId, 'req-1');
  });

  it('treats a duplicate clientRequestId as non-retryable', async () => {
    const deps: SubmitDeps = {
      create: async () => {
        throw new ApiError(409, { code: 'planning.site_request_duplicate' } as never);
      },
      submit: async (id) => ({ data: dto(id, 'submitted'), etag: 'W/"2"' }),
    };

    const outcome = await submitDraft(readyDraft(), 'EGP', () => {}, deps);
    assert.equal(outcome.status, 'failed');
    assert.equal(outcome.status === 'failed' && outcome.retryable, false);
  });

  it('marks a 500 as retryable and a 400 as not', async () => {
    const serverError: SubmitDeps = {
      create: async () => {
        throw new ApiError(500, {} as never);
      },
      submit: async (id) => ({ data: dto(id), etag: null }),
    };
    const clientError: SubmitDeps = {
      create: async () => {
        throw new ApiError(400, {} as never);
      },
      submit: async (id) => ({ data: dto(id), etag: null }),
    };

    const a = await submitDraft(readyDraft(), 'EGP', () => {}, serverError);
    const b = await submitDraft(readyDraft(), 'EGP', () => {}, clientError);

    assert.equal(a.status === 'failed' && a.retryable, true);
    assert.equal(b.status === 'failed' && b.retryable, false);
  });

  it('refuses to submit an incomplete draft without calling the server', async () => {
    let called = false;
    const deps: SubmitDeps = {
      create: async () => {
        called = true;
        return { data: dto('req-1'), etag: 'W/"1"' };
      },
      submit: async (id) => ({ data: dto(id), etag: null }),
    };

    const outcome = await submitDraft({ ...readyDraft(), workPackageId: null }, 'EGP', () => {}, deps);
    assert.equal(outcome.status, 'invalid');
    assert.equal(outcome.status === 'invalid' && outcome.reason, 'missing-work-package');
    assert.equal(called, false);
  });
});
