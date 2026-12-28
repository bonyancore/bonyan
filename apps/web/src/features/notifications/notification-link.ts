const SAFE_LOCALE_PREFIX = /^\/(ar|en)(?=\/|$)/i;
const CONTROL_OR_WHITESPACE = /[\u0000-\u001F\u007F\s]/;
const SCHEME_PREFIX = /^[a-z][a-z0-9+.-]*:/i;

/**
 * Validate and normalize a notification link so it can only point inside this application.
 * External URLs, protocol-relative URLs, `javascript:`/`data:` schemes, backslashes and
 * control characters are rejected. The locale prefix is removed so next-intl adds it back.
 */
export function getSafeNotificationLink(link: string | null | undefined): string | null {
  if (!link) {
    return null;
  }
  const trimmed = link.trim();
  if (!trimmed.startsWith("/") || trimmed.startsWith("//")) {
    return null;
  }
  if (CONTROL_OR_WHITESPACE.test(trimmed) || trimmed.includes("\\") || /%5c/i.test(trimmed)) {
    return null;
  }
  const stripped = trimmed.replace(SAFE_LOCALE_PREFIX, "");
  if (stripped === "" || stripped === "/") {
    return "/";
  }
  if (stripped.startsWith("//") || SCHEME_PREFIX.test(stripped)) {
    return null;
  }
  return stripped;
}

/** Encode a dynamic entity identifier for use in a path segment or query value. */
export function encodeNotificationId(id: string | null | undefined): string | null {
  if (!id) {
    return null;
  }
  const trimmed = id.trim();
  if (trimmed.length === 0 || trimmed.length > 256 || CONTROL_OR_WHITESPACE.test(trimmed)) {
    return null;
  }
  return encodeURIComponent(trimmed);
}

export interface NotificationSourceRecord {
  link?: string | null;
  entityType?: string | null;
  entityId?: string | null;
}

export function sourceHrefForNotification(
  notification: NotificationSourceRecord | null | undefined,
): string | null {
  if (!notification) {
    return null;
  }

  const safeLink = getSafeNotificationLink(notification.link);
  if (safeLink) {
    return safeLink;
  }

  const id = encodeNotificationId(notification.entityId);
  if (!id) {
    return null;
  }

  switch (notification.entityType) {
    case "approval_instance":
      return `/system/approvals/instances/${id}`;
    case "purchase_order":
      return `/procurement/purchase-orders/${id}`;
    case "purchase_request":
      return `/procurement/purchase-requests/${id}`;
    case "supplier_invoice":
      return `/procurement/supplier-invoices/${id}`;
    case "payment_batch":
      return `/procurement/payment-batches/${id}`;
    case "goods_receipt":
      return `/procurement/goods-receipts/${id}`;
    case "site_request":
      return `/site/requests/${id}`;
    case "budget":
      return `/cost/budgets?budgetId=${id}`;
    case "role":
      return `/system/roles?roleId=${id}`;
    case "project":
      return `/projects/${id}`;
    default:
      return null;
  }
}

export const getNotificationSourceLink = sourceHrefForNotification;
export const resolveNotificationLink = sourceHrefForNotification;
export const notificationSourceHref = sourceHrefForNotification;
