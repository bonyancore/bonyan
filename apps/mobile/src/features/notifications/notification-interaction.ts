import type { NotificationDto } from './api';
import {
  resolveMobileNotificationAction,
  type MobileNotificationActionResolution,
} from './notification-action-resolver';

export const NOTIFICATION_PRESS_LOCK_MS = 800;

export type NotificationPressOutcome = 'navigate' | 'details' | 'ignored';

export type MobilePressLock = {
  current: { id: string; at: number } | null;
};

export type MobileNotificationInteractionDeps = {
  markRead: (id: string) => void | Promise<void>;
  switchProject: (item: NotificationDto) => Promise<boolean>;
  navigate: (route: string) => void;
  openDetails: (item: NotificationDto) => void;
  resolve?: (item: NotificationDto) => MobileNotificationActionResolution;
  now?: () => number;
};

/**
 * Single mobile press handler:
 * - Marks an unread notification read optimistically without awaiting the network.
 * - Switches to the notification's project (if needed) before navigating.
 * - Falls back to the details BottomSheet when the switch fails or the destination is unsupported.
 * - Ignores a duplicate press on the same notification within the lock window.
 */
export async function handleMobileNotificationPress(
  item: NotificationDto,
  deps: MobileNotificationInteractionDeps,
  lock: MobilePressLock = { current: null },
): Promise<NotificationPressOutcome> {
  const now = deps.now ?? Date.now;
  const locked = lock.current;
  if (locked && locked.id === item.id && now() - locked.at < NOTIFICATION_PRESS_LOCK_MS) {
    return 'ignored';
  }
  lock.current = { id: item.id, at: now() };

  const resolve = deps.resolve ?? resolveMobileNotificationAction;
  const action = resolve(item);

  if (!item.isRead) {
    void deps.markRead(item.id);
  }

  if (action.type === 'navigate') {
    const switched = await deps.switchProject(item);
    if (switched) {
      deps.navigate(action.route);
      return 'navigate';
    }
    deps.openDetails({ ...item, isRead: true });
    return 'details';
  }

  deps.openDetails(item.isRead ? item : { ...item, isRead: true });
  return 'details';
}

/**
 * Opens the related CTA of a details sheet through the same project-aware path.
 * Returns true when navigation happened; false keeps the sheet open.
 */
export async function handleMobileRelatedAction(
  item: NotificationDto,
  action: MobileNotificationActionResolution,
  deps: Pick<MobileNotificationInteractionDeps, 'switchProject' | 'navigate'>,
): Promise<boolean> {
  const route = action.type === 'navigate' ? action.route : action.relatedRoute;
  if (!route) return false;
  const switched = await deps.switchProject(item);
  if (!switched) return false;
  deps.navigate(route);
  return true;
}

export type NotificationProjectSwitchDeps = {
  activeProjectId: string | null;
  projects: ReadonlyArray<{ id: string }>;
  refreshPermissions: (projectId: string) => Promise<void>;
  selectProject: (projectId: string) => void;
  onUnavailable: () => void;
};

/**
 * Ensures the notification's project is active and its permission context is refreshed
 * before project-scoped requests start. Inaccessible projects or a failed refresh keep the
 * previous project and report the failure instead of navigating.
 */
export async function switchNotificationProject(
  item: { projectId?: string | null },
  deps: NotificationProjectSwitchDeps,
): Promise<boolean> {
  if (!item.projectId || item.projectId === deps.activeProjectId) {
    return true;
  }
  if (!deps.projects.some((project) => project.id === item.projectId)) {
    deps.onUnavailable();
    return false;
  }
  try {
    await deps.refreshPermissions(item.projectId);
    deps.selectProject(item.projectId);
    return true;
  } catch {
    deps.onUnavailable();
    return false;
  }
}
