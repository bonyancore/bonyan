import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { ar } from '@/core/i18n/locales/ar';
import { en } from '@/core/i18n/locales/en';

import {
  CATEGORY_LABEL_KEYS,
  categoryLabelKey,
  formatNotificationCreatedAt,
  PRIORITY_LABEL_KEYS,
  priorityLabelKey,
  priorityStatus,
  relatedActionPresentation,
} from '../notification-labels';

function lookup(resources: Record<string, unknown>, path: string): string | undefined {
  const value = path
    .split('.')
    .reduce<unknown>(
      (node, key) =>
        node && typeof node === 'object'
          ? (node as Record<string, unknown>)[key]
          : undefined,
      resources,
    );
  return typeof value === 'string' ? value : undefined;
}

describe('mobile notification details labels', () => {
  it('localizes every category and priority in both Arabic and English', () => {
    const keys = [
      ...Object.values(CATEGORY_LABEL_KEYS),
      ...Object.values(PRIORITY_LABEL_KEYS),
    ];
    for (const key of keys) {
      const enLabel = lookup(en as unknown as Record<string, unknown>, key);
      const arLabel = lookup(ar as unknown as Record<string, unknown>, key);
      assert.ok(enLabel && enLabel.length > 0, `missing English label for ${key}`);
      assert.ok(arLabel && arLabel.length > 0, `missing Arabic label for ${key}`);
      assert.notEqual(arLabel, enLabel, `Arabic label for ${key} should be translated`);
    }

    assert.equal(categoryLabelKey('Approval'), 'notifications.categories.approval');
    assert.equal(categoryLabelKey('task'), 'notifications.categories.task');
    assert.equal(priorityLabelKey('High'), 'notifications.priorities.high');
    assert.equal(categoryLabelKey('unknown-category'), null);
    assert.equal(priorityLabelKey('unknown-priority'), null);
  });

  it('localizes the sheet labels used by the details BottomSheet', () => {
    for (const key of [
      'notifications.categoryLabel',
      'notifications.priorityLabel',
      'notifications.sourceLabel',
      'notifications.createdAtLabel',
      'notifications.statusLabel',
      'notifications.readState',
      'notifications.unreadState',
      'notifications.noRelatedAction',
      'notifications.close',
      'notifications.untitled',
    ]) {
      assert.ok(lookup(en as unknown as Record<string, unknown>, key), `missing en ${key}`);
      assert.ok(lookup(ar as unknown as Record<string, unknown>, key), `missing ar ${key}`);
    }
  });

  it('maps priorities to badge statuses', () => {
    assert.equal(priorityStatus('urgent'), 'danger');
    assert.equal(priorityStatus('critical'), 'danger');
    assert.equal(priorityStatus('high'), 'warning');
    assert.equal(priorityStatus('normal'), 'info');
    assert.equal(priorityStatus('other'), 'neutral');
  });

  it('formats the created date for Arabic and English and keeps invalid values', () => {
    const iso = '2026-12-01T10:00:00Z';
    const enDate = formatNotificationCreatedAt(iso, 'en');
    const arDate = formatNotificationCreatedAt(iso, 'ar');
    assert.ok(enDate.length > 0 && !enDate.includes('T'));
    assert.ok(arDate.length > 0 && !arDate.includes('T'));
    assert.equal(formatNotificationCreatedAt('not-a-date', 'en'), 'not-a-date');
  });

  it('shows the related CTA only for a details resolution with a safe route and label', () => {
    assert.deepEqual(
      relatedActionPresentation({
        type: 'details',
        relatedRoute: '/(app)/projects/p-1',
        relatedActionLabelKey: 'notifications.viewProject',
      }),
      { route: '/(app)/projects/p-1', labelKey: 'notifications.viewProject' },
    );
    assert.equal(relatedActionPresentation({ type: 'details' }), null);
    assert.equal(
      relatedActionPresentation({
        type: 'details',
        relatedRoute: '/(app)/projects/p-1',
      }),
      null,
    );
    assert.equal(
      relatedActionPresentation({
        type: 'navigate',
        route: '/(app)/approvals/inst-1',
        actionLabelKey: 'notifications.reviewApproval',
        destination: 'approval_instance',
      }),
      null,
    );
  });
});
