import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  computeNextRetryIso,
  type OutboxRecord,
  scopeOutboxRecords,
} from '../outbox';

function makeRecord(overrides: Partial<OutboxRecord>): OutboxRecord {
  return {
    localRecordId: 'rec-1',
    tenantId: 'tenant-a',
    userId: 'user-1',
    projectId: 'proj-1',
    entityType: 'site_request',
    title: 'Portland cement',
    endpointPath: '/api/v1/planning/site-requests',
    httpMethod: 'POST',
    localEntityId: 'rec-1',
    serverEntityId: null,
    operationType: 'create',
    payloadVersion: 1,
    payloadJson: '{}',
    idempotencyKey: 'idem-1',
    ifMatch: null,
    createdAt: '2026-12-16T10:00:00.000Z',
    updatedAt: '2026-12-16T10:00:00.000Z',
    retryCount: 0,
    nextRetryAt: null,
    syncStatus: 'pending',
    lastErrorCategory: null,
    lastErrorMessage: null,
    ...overrides,
  };
}

describe('offline outbox helpers', () => {
  it('isolates queued records strictly by tenantId and userId', () => {
    const records: OutboxRecord[] = [
      makeRecord({ localRecordId: '1', tenantId: 'tenant-a', userId: 'user-1' }),
      makeRecord({ localRecordId: '2', tenantId: 'tenant-a', userId: 'user-2' }),
      makeRecord({ localRecordId: '3', tenantId: 'tenant-b', userId: 'user-1' }),
    ];

    const scoped = scopeOutboxRecords(records, 'tenant-a', 'user-1');
    assert.equal(scoped.length, 1);
    assert.equal(scoped[0]?.localRecordId, '1');
    assert.deepEqual(scopeOutboxRecords(records, null, 'user-1'), []);
    assert.deepEqual(scopeOutboxRecords(records, 'tenant-a', null), []);
  });

  it('computes exponential backoff capped at 60 seconds', () => {
    const baseMs = Date.parse('2026-12-16T12:00:00.000Z');
    const first = Date.parse(computeNextRetryIso(1, baseMs));
    const third = Date.parse(computeNextRetryIso(3, baseMs));
    const tenth = Date.parse(computeNextRetryIso(10, baseMs));

    assert.equal(first - baseMs, 2_000);
    assert.equal(third - baseMs, 8_000);
    assert.equal(tenth - baseMs, 60_000);
  });
});
