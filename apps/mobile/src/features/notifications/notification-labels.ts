import type {
  MobileNotificationActionLabelKey,
  MobileNotificationActionResolution,
} from './notification-action-resolver';

export type NotificationPriorityStatus = 'danger' | 'warning' | 'info' | 'neutral';

export const CATEGORY_LABEL_KEYS = {
  approval: 'notifications.categories.approval',
  security: 'notifications.categories.security',
  procurement: 'notifications.categories.procurement',
  site: 'notifications.categories.site',
  budget: 'notifications.categories.budget',
  cashflow: 'notifications.categories.cashflow',
  core: 'notifications.categories.core',
  account: 'notifications.categories.account',
  system: 'notifications.categories.system',
  file: 'notifications.categories.file',
  contracts: 'notifications.categories.contracts',
  task: 'notifications.categories.task',
} as const;

export const PRIORITY_LABEL_KEYS = {
  normal: 'notifications.priorities.normal',
  high: 'notifications.priorities.high',
  critical: 'notifications.priorities.critical',
  urgent: 'notifications.priorities.urgent',
} as const;

export type KnownCategory = keyof typeof CATEGORY_LABEL_KEYS;
export type KnownPriority = keyof typeof PRIORITY_LABEL_KEYS;

export function categoryLabelKey(
  category: string,
): (typeof CATEGORY_LABEL_KEYS)[KnownCategory] | null {
  const key = category.trim().toLowerCase() as KnownCategory;
  return CATEGORY_LABEL_KEYS[key] ?? null;
}

export function priorityLabelKey(
  priority: string,
): (typeof PRIORITY_LABEL_KEYS)[KnownPriority] | null {
  const key = priority.trim().toLowerCase() as KnownPriority;
  return PRIORITY_LABEL_KEYS[key] ?? null;
}

export function priorityStatus(priority: string): NotificationPriorityStatus {
  const normalized = priority.trim().toLowerCase();
  if (normalized === 'urgent' || normalized === 'critical') return 'danger';
  if (normalized === 'high') return 'warning';
  if (normalized === 'normal') return 'info';
  return 'neutral';
}

export function formatNotificationCreatedAt(value: string, language: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  try {
    return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-US', {
      dateStyle: 'medium',
      timeStyle: 'short',
    }).format(date);
  } catch {
    return value;
  }
}

export type RelatedActionPresentation = {
  route: string;
  labelKey: MobileNotificationActionLabelKey;
};

/**
 * The details sheet only offers a related CTA when the resolver produced a safe, native
 * details resolution with both a route and a label. Navigable resolutions never open the sheet.
 */
export function relatedActionPresentation(
  action: MobileNotificationActionResolution,
): RelatedActionPresentation | null {
  if (action.type !== 'details') return null;
  if (!action.relatedRoute || !action.relatedActionLabelKey) return null;
  return { route: action.relatedRoute, labelKey: action.relatedActionLabelKey };
}
