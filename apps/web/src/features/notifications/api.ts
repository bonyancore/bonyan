import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";
import { apiRequest } from "@/lib/api/client";

export type UpdateNotificationPreferenceRequest =
  components["schemas"]["UpdateNotificationPreferenceRequest"];

export interface NotificationDto {
  id: string;
  templateCode: string;
  category: string;
  module?: string | null;
  moduleCode?: string | null;
  title: string;
  body: string;
  link: string | null;
  entityType?: string | null;
  entityId?: string | null;
  projectId?: string | null;
  priority: string;
  isRead: boolean;
  isArchived: boolean;
  createdAt: string;
}

export interface NotificationInboxCursor {
  cursorCreatedAt: string;
  cursorId: string;
}

export interface NotificationInboxPage {
  items: NotificationDto[];
  hasMore: boolean;
  nextCursorCreatedAt: string | null;
  nextCursorId: string | null;
}

export interface NotificationPreferenceDto {
  category: string;
  channel: string;
  enabled: boolean;
  digestMode: string;
  quietHoursFrom: string | null;
  quietHoursTo: string | null;
}

export interface NotificationTemplateDto {
  id: string;
  code: string;
  locale: string;
  channel: string;
  version: number;
  status: string;
  subject: string | null;
  body: string;
  category: string;
  isMandatory: boolean;
}

export interface UpdateNotificationTemplateRequest {
  subject: string | null;
  body: string;
  status?: string | null;
}

export interface UpdateQuietHoursRequest {
  quietHoursFrom: string | null;
  quietHoursTo: string | null;
  categories?: string[];
}

export async function fetchNotificationInbox(params?: {
  cursor?: NotificationInboxCursor;
  pageSize?: number;
  unreadOnly?: boolean;
  includeArchived?: boolean;
}): Promise<NotificationInboxPage> {
  const hasBothCursors = Boolean(
    params?.cursor?.cursorCreatedAt && params?.cursor?.cursorId,
  );
  const res = await openapiRequest("/api/v1/platform/notifications/inbox", "get", {
    query: {
      cursorCreatedAt: hasBothCursors ? params?.cursor?.cursorCreatedAt : undefined,
      cursorId: hasBothCursors ? params?.cursor?.cursorId : undefined,
      pageSize: params?.pageSize ?? 25,
      unreadOnly: params?.unreadOnly,
      includeArchived: params?.includeArchived,
    },
  });
  const raw = res.data as Partial<NotificationInboxPage> | undefined;
  return {
    items: Array.isArray(raw?.items) ? raw.items : [],
    hasMore: Boolean(raw?.hasMore),
    nextCursorCreatedAt: raw?.nextCursorCreatedAt ?? null,
    nextCursorId: raw?.nextCursorId ?? null,
  };
}

export async function fetchUnreadNotificationCount(): Promise<number> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/inbox/unread-count",
    "get",
  );
  const raw = res.data as { count?: number; unreadCount?: number } | number | undefined;
  if (typeof raw === "number") return raw;
  return raw?.unreadCount ?? raw?.count ?? 0;
}

export async function markNotificationRead(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/{id}/read", "post", {
    pathParams: { id },
    idempotent: true,
  });
}

export async function archiveNotification(id: string): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/{id}/archive", "post", {
    pathParams: { id },
    idempotent: true,
  });
}

export async function markAllNotificationsRead(idempotencyKey: string): Promise<void> {
  await openapiRequest("/api/v1/platform/notifications/inbox/read-all", "post", {
    idempotent: idempotencyKey,
  });
}

export async function fetchNotificationPreferences(): Promise<NotificationPreferenceDto[]> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/preferences",
    "get",
  );
  const raw = res.data as unknown as
    | { items?: NotificationPreferenceDto[] }
    | NotificationPreferenceDto[]
    | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function updateNotificationPreference(
  body: UpdateNotificationPreferenceRequest,
): Promise<NotificationPreferenceDto> {
  const res = await openapiRequest("/api/v1/platform/notifications/preferences", "put", {
    body,
  });
  return res.data as unknown as NotificationPreferenceDto;
}

export async function updateQuietHours(
  body: UpdateQuietHoursRequest,
): Promise<NotificationPreferenceDto[]> {
  const res = await apiRequest<{ items?: NotificationPreferenceDto[] }>(
    "/api/v1/platform/notifications/preferences/quiet-hours",
    { method: "PUT", body },
  );
  return Array.isArray(res.data?.items) ? res.data.items : [];
}

export async function fetchNotificationTemplates(): Promise<NotificationTemplateDto[]> {
  const res = await openapiRequest(
    "/api/v1/platform/notifications/templates",
    "get",
  );
  const raw = res.data as unknown as
    | NotificationTemplateDto[]
    | { items?: NotificationTemplateDto[] }
    | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function updateNotificationTemplate(
  id: string,
  body: UpdateNotificationTemplateRequest,
): Promise<NotificationTemplateDto> {
  const res = await apiRequest<NotificationTemplateDto>(
    `/api/v1/platform/notifications/templates/${encodeURIComponent(id)}`,
    { method: "PUT", body },
  );
  return res.data;
}
