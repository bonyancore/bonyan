import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { resolveNotificationDeepLink } from '../deep-link';

describe('resolveNotificationDeepLink', () => {
  it('maps purchase request, approval, and project links to mobile routes', () => {
    const uuid = '123e4567-e89b-12d3-a456-426614174000';
    assert.equal(
      resolveNotificationDeepLink(`/procurement/purchase-requests/${uuid}`),
      `/(app)/requests/${uuid}`,
    );
    assert.equal(
      resolveNotificationDeepLink(`/api/v1/platform/approvals/instances/${uuid}`),
      `/(app)/approvals/${uuid}`,
    );
    assert.equal(
      resolveNotificationDeepLink(`/projects/${uuid}`),
      `/(app)/projects/${uuid}`,
    );
    assert.equal(resolveNotificationDeepLink(null), null);
  });
});
