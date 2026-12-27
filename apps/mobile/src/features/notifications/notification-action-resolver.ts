import type { NotificationDto } from './api';

export type MobileNotificationDestination =
  | 'approval_instance'
  | 'purchase_order'
  | 'purchase_request'
  | 'project';

export type MobileNotificationActionLabelKey =
  | 'notifications.reviewApproval'
  | 'notifications.viewApproval'
  | 'notifications.viewPurchaseOrder'
  | 'notifications.viewPurchaseRequest'
  | 'notifications.viewProject';

/**
 * Native resolution of a notification:
 * - `navigate`: push the exact Expo Router route.
 * - `details`: open the notification details BottomSheet (optionally with a related CTA route).
 */
export type MobileNotificationActionResolution =
  | {
      type: 'navigate';
      route: string;
      actionLabelKey: MobileNotificationActionLabelKey;
      destination: MobileNotificationDestination;
    }
  | {
      type: 'details';
      relatedRoute?: string;
      relatedActionLabelKey?: MobileNotificationActionLabelKey;
    };

export type MobileNotificationSource = Pick<
  NotificationDto,
  'templateCode' | 'category'
> &
  Partial<
    Pick<NotificationDto, 'entityType' | 'entityId' | 'projectId' | 'moduleCode' | 'link'>
  >;

const CONTROL_OR_WHITESPACE = /[\u0000-\u001F\u007F\s]/;

function encodeEntityId(id: string | null | undefined): string | null {
  if (!id) return null;
  const trimmed = id.trim();
  if (trimmed.length === 0 || trimmed.length > 256 || CONTROL_OR_WHITESPACE.test(trimmed)) {
    return null;
  }
  return encodeURIComponent(trimmed);
}

function normalizeEntityType(entityType: string | null | undefined): string | null {
  const normalized = entityType?.trim().toLowerCase() ?? '';
  return normalized.length > 0 ? normalized : null;
}

function navigate(
  route: string,
  actionLabelKey: MobileNotificationActionLabelKey,
  destination: MobileNotificationDestination,
): MobileNotificationActionResolution {
  return { type: 'navigate', route, actionLabelKey, destination };
}

/**
 * Entity types mapped to real native routes. Web links are never passed to Expo Router, and
 * `site_request` is intentionally not mapped to the purchase-request route.
 */
function resolveEntityRoute(
  source: MobileNotificationSource,
  labelOverride?: MobileNotificationActionLabelKey,
): MobileNotificationActionResolution | null {
  const entityType = normalizeEntityType(source.entityType);
  if (!entityType) return null;

  const id = encodeEntityId(source.entityId);
  if (!id) return null;

  switch (entityType) {
    case 'approval_instance':
      return navigate(
        `/(app)/approvals/${id}`,
        labelOverride ?? 'notifications.viewApproval',
        'approval_instance',
      );
    case 'purchase_order':
      return navigate(
        `/(app)/purchase-orders/${id}`,
        'notifications.viewPurchaseOrder',
        'purchase_order',
      );
    case 'purchase_request':
      return navigate(
        `/(app)/requests/${id}`,
        'notifications.viewPurchaseRequest',
        'purchase_request',
      );
    case 'project':
      return navigate(`/(app)/projects/${id}`, 'notifications.viewProject', 'project');
    default:
      return null;
  }
}

function resolveByTemplate(
  source: MobileNotificationSource,
): MobileNotificationActionResolution | null {
  const templateCode = source.templateCode?.trim() ?? '';
  switch (templateCode) {
    case 'approval.requested':
      return resolveEntityRoute(source, 'notifications.reviewApproval');
    case 'approval.approved':
    case 'approval.rejected':
      return resolveEntityRoute(source, 'notifications.viewApproval');
    default:
      return null;
  }
}

/**
 * Pure resolver for mobile notification press behavior. Follows the same semantic destination
 * rules as the web resolver, translated to native routes. Unsupported destinations use the
 * details sheet rather than navigating to a general tab.
 */
export function resolveMobileNotificationAction(
  source: MobileNotificationSource | null | undefined,
): MobileNotificationActionResolution {
  if (!source) return { type: 'details' };

  return resolveByTemplate(source) ?? resolveEntityRoute(source) ?? { type: 'details' };
}

export function mobileNotificationRoute(
  source: MobileNotificationSource | null | undefined,
): string | null {
  const resolution = resolveMobileNotificationAction(source);
  return resolution.type === 'navigate'
    ? resolution.route
    : (resolution.relatedRoute ?? null);
}
