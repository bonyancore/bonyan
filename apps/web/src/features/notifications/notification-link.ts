export function getSafeNotificationLink(link: string | null | undefined): string | null {
  if (!link) {
    return null;
  }
  const trimmed = link.trim();
  if (!trimmed.startsWith("/") || trimmed.startsWith("//")) {
    return null;
  }
  if (/[\r\n]/.test(trimmed) || trimmed.includes("\\")) {
    return null;
  }
  const stripped = trimmed.replace(/^\/(ar|en)(?=\/|$)/, "");
  return stripped || "/";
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

  const id = notification.entityId;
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
    default:
      return null;
  }
}

export const getNotificationSourceLink = sourceHrefForNotification;
export const resolveNotificationLink = sourceHrefForNotification;
export const notificationSourceHref = sourceHrefForNotification;
