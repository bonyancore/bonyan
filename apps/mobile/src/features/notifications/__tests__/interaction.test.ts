import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import type { NotificationDto } from '../api';
import { resolveMobileNotificationAction } from '../notification-action-resolver';
import {
  handleMobileNotificationPress,
  handleMobileRelatedAction,
  NOTIFICATION_PRESS_LOCK_MS,
  switchNotificationProject,
  type MobileNotificationInteractionDeps,
  type MobilePressLock,
  type NotificationProjectSwitchDeps,
} from '../notification-interaction';

function makeNotification(overrides: Partial<NotificationDto> = {}): NotificationDto {
  return {
    id: 'n-1',
    templateCode: 'approval.requested',
    category: 'approval',
    title: 'Approval requested',
    body: 'Review the purchase order',
    link: '/system/approvals/instances/inst-1',
    entityType: 'approval_instance',
    entityId: 'inst-1',
    projectId: null,
    moduleCode: 'platform',
    priority: 'normal',
    isRead: false,
    isArchived: false,
    createdAt: '2026-12-01T10:00:00Z',
    ...overrides,
  };
}

type Calls = {
  order: string[];
  marked: string[];
  navigated: string[];
  details: NotificationDto[];
};

function makeDeps(overrides: Partial<MobileNotificationInteractionDeps> = {}) {
  const calls: Calls = { order: [], marked: [], navigated: [], details: [] };
  const deps: MobileNotificationInteractionDeps = {
    markRead: (id) => {
      calls.order.push('markRead');
      calls.marked.push(id);
    },
    switchProject: async () => {
      calls.order.push('switchProject');
      return true;
    },
    navigate: (route) => {
      calls.order.push('navigate');
      calls.navigated.push(route);
    },
    openDetails: (item) => {
      calls.order.push('openDetails');
      calls.details.push(item);
    },
    resolve: resolveMobileNotificationAction,
    ...overrides,
  };
  return { deps, calls };
}

describe('mobile notification press interaction', () => {
  it('marks an unread notification read, switches project, then navigates to the exact route', async () => {
    const { deps, calls } = makeDeps();
    const item = makeNotification({ projectId: 'proj-b' });

    const outcome = await handleMobileNotificationPress(item, deps);

    assert.equal(outcome, 'navigate');
    assert.deepEqual(calls.marked, ['n-1']);
    assert.deepEqual(calls.navigated, ['/(app)/approvals/inst-1']);
    assert.deepEqual(calls.details, []);
    assert.deepEqual(calls.order, ['markRead', 'switchProject', 'navigate']);
  });

  it('does not send a mark-read request for an already read notification', async () => {
    const { deps, calls } = makeDeps();

    const outcome = await handleMobileNotificationPress(
      makeNotification({ id: 'n-read', isRead: true }),
      deps,
    );

    assert.equal(outcome, 'navigate');
    assert.deepEqual(calls.marked, []);
    assert.deepEqual(calls.navigated, ['/(app)/approvals/inst-1']);
  });

  it('does not block navigation on a slow mark-read request', async () => {
    let releaseRead: (() => void) | undefined;
    const slowRead = new Promise<void>((resolve) => {
      releaseRead = resolve;
    });
    const { deps, calls } = makeDeps({
      markRead: () => slowRead,
    });

    const outcome = await handleMobileNotificationPress(makeNotification(), deps);

    assert.equal(outcome, 'navigate');
    assert.deepEqual(calls.navigated, ['/(app)/approvals/inst-1']);
    releaseRead?.();
  });

  it('opens the details sheet for unsupported targets and marks them read', async () => {
    const { deps, calls } = makeDeps();
    const item = makeNotification({
      id: 'n-site',
      templateCode: 'planning.site_request_confirmed',
      category: 'site',
      entityType: 'site_request',
      entityId: 'sr-1',
      link: '/site/requests/sr-1',
    });

    const outcome = await handleMobileNotificationPress(item, deps);

    assert.equal(outcome, 'details');
    assert.deepEqual(calls.navigated, []);
    assert.deepEqual(calls.marked, ['n-site']);
    assert.equal(calls.details.length, 1);
    assert.equal(calls.details[0].id, 'n-site');
    assert.equal(calls.details[0].isRead, true);
  });

  it('keeps the details sheet open when the project switch fails', async () => {
    const { deps, calls } = makeDeps({
      switchProject: async () => false,
    });
    const item = makeNotification({ projectId: 'proj-inaccessible' });

    const outcome = await handleMobileNotificationPress(item, deps);

    assert.equal(outcome, 'details');
    assert.deepEqual(calls.navigated, []);
    assert.equal(calls.details.length, 1);
    assert.equal(calls.details[0].id, 'n-1');
    assert.equal(calls.details[0].isRead, true);
  });

  it('ignores a duplicate press on the same notification inside the lock window', async () => {
    let clock = 1000;
    const { deps, calls } = makeDeps({ now: () => clock });
    const lock: MobilePressLock = { current: null };
    const item = makeNotification();

    const first = await handleMobileNotificationPress(item, deps, lock);
    const second = await handleMobileNotificationPress(item, deps, lock);
    clock += NOTIFICATION_PRESS_LOCK_MS + 1;
    const third = await handleMobileNotificationPress(item, deps, lock);

    assert.equal(first, 'navigate');
    assert.equal(second, 'ignored');
    assert.equal(third, 'navigate');
    assert.equal(calls.navigated.length, 2);
    assert.deepEqual(calls.marked, ['n-1', 'n-1']);
  });

  it('opens the related CTA through the project-aware path and closes on success only', async () => {
    const { deps, calls } = makeDeps();
    const item = makeNotification();
    const action = { type: 'details' as const, relatedRoute: '/(app)/projects/p-1' };

    const opened = await handleMobileRelatedAction(item, action, deps);
    assert.equal(opened, true);
    assert.deepEqual(calls.navigated, ['/(app)/projects/p-1']);

    const failing = makeDeps({ switchProject: async () => false });
    const blocked = await handleMobileRelatedAction(item, action, failing.deps);
    assert.equal(blocked, false);
    assert.deepEqual(failing.calls.navigated, []);

    const noRoute = await handleMobileRelatedAction(item, { type: 'details' }, deps);
    assert.equal(noRoute, false);
  });
});

describe('mobile notification project context', () => {
  function makeProjectDeps(
    overrides: Partial<NotificationProjectSwitchDeps> = {},
  ) {
    const order: string[] = [];
    let unavailable = 0;
    const deps: NotificationProjectSwitchDeps = {
      activeProjectId: 'proj-a',
      projects: [{ id: 'proj-a' }, { id: 'proj-b' }],
      refreshPermissions: async (projectId) => {
        order.push(`refresh:${projectId}`);
      },
      selectProject: (projectId) => {
        order.push(`select:${projectId}`);
      },
      onUnavailable: () => {
        unavailable += 1;
      },
      ...overrides,
    };
    return { deps, order, getUnavailable: () => unavailable };
  }

  it('does nothing when the notification has no project or the active project is already correct', async () => {
    const { deps, order, getUnavailable } = makeProjectDeps();

    assert.equal(await switchNotificationProject({ projectId: null }, deps), true);
    assert.equal(await switchNotificationProject({ projectId: 'proj-a' }, deps), true);
    assert.deepEqual(order, []);
    assert.equal(getUnavailable(), 0);
  });

  it('refreshes permissions and selects the project before navigation', async () => {
    const { deps, order, getUnavailable } = makeProjectDeps();

    assert.equal(await switchNotificationProject({ projectId: 'proj-b' }, deps), true);
    assert.deepEqual(order, ['refresh:proj-b', 'select:proj-b']);
    assert.equal(getUnavailable(), 0);
  });

  it('rejects a project the user cannot access without refreshing permissions', async () => {
    const { deps, order, getUnavailable } = makeProjectDeps();

    assert.equal(await switchNotificationProject({ projectId: 'proj-x' }, deps), false);
    assert.deepEqual(order, []);
    assert.equal(getUnavailable(), 1);
  });

  it('keeps the previous project and reports an error when permissions cannot be refreshed', async () => {
    const { deps, order, getUnavailable } = makeProjectDeps({
      refreshPermissions: async () => {
        throw new Error('network down');
      },
    });

    assert.equal(await switchNotificationProject({ projectId: 'proj-b' }, deps), false);
    assert.deepEqual(order, []);
    assert.equal(getUnavailable(), 1);
  });
});
