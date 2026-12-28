import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  resolveMobileNotificationAction,
  type MobileNotificationSource,
} from '../notification-action-resolver';

const base: MobileNotificationSource = {
  templateCode: 'approval.requested',
  category: 'approval',
  entityType: 'approval_instance',
  entityId: '11111111-1111-7111-8111-111111111111',
  projectId: null,
  moduleCode: 'platform',
  link: '/system/approvals/instances/11111111-1111-7111-8111-111111111111',
};

describe('mobile notification action resolver', () => {
  it('opens the exact approval instance for requested, approved, and rejected', () => {
    for (const templateCode of ['approval.requested', 'approval.approved', 'approval.rejected']) {
      const result = resolveMobileNotificationAction({ ...base, templateCode });
      assert.equal(result.type, 'navigate');
      if (result.type === 'navigate') {
        assert.equal(
          result.route,
          '/(app)/approvals/11111111-1111-7111-8111-111111111111',
        );
        assert.equal(result.destination, 'approval_instance');
      }
    }

    const requested = resolveMobileNotificationAction(base);
    assert.equal(
      requested.type === 'navigate' ? requested.actionLabelKey : null,
      'notifications.reviewApproval',
    );
    const approved = resolveMobileNotificationAction({
      ...base,
      templateCode: 'approval.approved',
    });
    assert.equal(
      approved.type === 'navigate' ? approved.actionLabelKey : null,
      'notifications.viewApproval',
    );
  });

  it('opens purchase orders and purchase requests on their native detail routes', () => {
    const po = resolveMobileNotificationAction({
      templateCode: 'procurement.po_updated',
      category: 'procurement',
      entityType: 'purchase_order',
      entityId: 'po-42',
    });
    assert.equal(po.type, 'navigate');
    if (po.type === 'navigate') {
      assert.equal(po.route, '/(app)/purchase-orders/po-42');
    }

    const pr = resolveMobileNotificationAction({
      templateCode: 'procurement.pr_updated',
      category: 'procurement',
      entityType: 'purchase_request',
      entityId: 'pr/7',
    });
    assert.equal(pr.type, 'navigate');
    if (pr.type === 'navigate') {
      assert.equal(pr.route, '/(app)/requests/pr%2F7');
    }
  });

  it('does not map site_request to the purchase request route', () => {
    const result = resolveMobileNotificationAction({
      templateCode: 'planning.site_request_updated',
      category: 'site',
      entityType: 'site_request',
      entityId: 'sr-1',
      link: '/site/requests/sr-1',
    });
    assert.deepEqual(result, { type: 'details' });
  });

  it('falls back to details for missing IDs and unsupported entity types', () => {
    assert.deepEqual(
      resolveMobileNotificationAction({ ...base, entityId: null, link: null }),
      { type: 'details' },
    );
    assert.deepEqual(
      resolveMobileNotificationAction({
        templateCode: 'cost.budget_approved',
        category: 'budget',
        entityType: 'budget',
        entityId: 'b-1',
        link: '/cost/budgets?budgetId=b-1',
      }),
      { type: 'details' },
    );
    assert.deepEqual(resolveMobileNotificationAction(null), { type: 'details' });
  });

  it('never passes web links into Expo Router', () => {
    const result = resolveMobileNotificationAction({
      templateCode: 'unknown.template',
      category: 'approval',
      entityType: 'unknown_entity',
      entityId: 'x',
      link: '/(app)/approvals/instances/x',
    });
    assert.deepEqual(result, { type: 'details' });
  });
});
