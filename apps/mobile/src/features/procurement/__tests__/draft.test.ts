import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { queryKeys } from '../../../core/query/keys';

describe('purchaseRequests queryKeys', () => {
  it('scopes purchase request detail keys by tenant, user, and id', () => {
    const k1 = queryKeys.purchaseRequests.detail('t1', 'u1', 'pr-1');
    const k2 = queryKeys.purchaseRequests.detail('t2', 'u1', 'pr-1');
    const k3 = queryKeys.purchaseRequests.detail('t1', 'u2', 'pr-1');

    assert.notDeepEqual(k1, k2);
    assert.notDeepEqual(k1, k3);
  });
});
