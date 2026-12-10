import { openapiRequest } from "@/lib/api/openapi";

export interface NotificationItem {
  id: string;
  title?: string;
  body?: string;
  category?: string;
  isRead?: boolean;
  isArchived?: boolean;
  createdAt?: string;
  targetUrl?: string | null;
}

export interface NotificationInboxPage {
  items: NotificationItem[];
  nextCursor?: string | null;
}

export async function fetchNotificationInbox(params?: {
  cursorId?: string;
  pageSize?: number;
  unreadOnly?: boolean;
}): Promise<NotificationInboxPage> {
  const res = await openapiRequest("/api/v1/platform/notifications/inbox", "get", {
    query: {
      cursorId: params?.cursorId,
      pageSize: params?.pageSize ?? 20,
      unreadOnly: params?.unreadOnly,
    },
  });
  const raw = res.data as unknown as Partial<NotificationInboxPage> | undefined;
  return {
    items: Array.isArray(raw?.items) ? raw.items : [],
    nextCursor: raw?.nextCursor ?? null,
  };
}

export async function fetchUnreadNotificationCount(): Promise<number> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/inbox/unread-count",
    "get",
  );
  const raw = res.data as unknown as { count?: number; unreadCount?: number } | number | undefined;
  if (typeof raw === "number") return raw;
  return raw?.count ?? raw?.unreadCount ?? 0;
}

export async function markNotificationRead(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/{id}/read", "post", {
    pathParams: { id },
  });
}

export async function archiveNotification(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/{id}/archive", "post", {
    pathParams: { id },
  });
}

export async function markAllNotificationsRead(): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/read-all", "post");
}

export async function fetchNotificationPreferences(): Promise<Record<string, unknown>> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/preferences",
    "get",
  );
  return (res.data as unknown as Record<string, unknown>) ?? {};
}

export async function updateNotificationPreferences(
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/preferences", "put", {
    body: body as never,
  });
}

export async function fetchNotificationTemplates(): Promise<unknown[]> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/templates",
    "get",
  );
  const raw = res.data as unknown as unknown[] | { items?: unknown[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}
