import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";

export type AuditVerifyChainRequest = components["schemas"]["AuditVerifyChainRequest"];

export interface AuditLogItemDto {
  id: string;
  chainSeq: number;
  at: string;
  userId: string | null;
  actorType: string;
  moduleCode: string;
  entityType: string;
  entityId: string | null;
  projectId: string | null;
  action: string;
  changedFields: string[] | null;
  before: string | null;
  after: string | null;
  reason: string | null;
  ip: string | null;
  userAgent: string | null;
  correlationId: string | null;
  hashVersion: number;
}

export interface AuditCursor {
  cursorAt: string;
  cursorId: string;
}

export interface AuditSearchPageDto {
  items: AuditLogItemDto[];
  hasMore: boolean;
  nextCursorAt: string | null;
  nextCursorId: string | null;
}

export interface AuditSearchFilters {
  userId?: string;
  entityType?: string;
  entityId?: string;
  action?: string;
  projectId?: string;
  from?: string;
  to?: string;
  limit?: number;
}

export interface AuditChainVerifyResultDto {
  ok: boolean;
  verificationScope: string;
  rangeStartSeq: number | null;
  rangeEndSeq: number | null;
  checkedCount: number;
  leadingBoundaryVerified: boolean;
  trailingBoundaryVerified: boolean;
  firstBrokenId: string | null;
  failureReason: string | null;
}

export async function searchAuditLog(
  filters: AuditSearchFilters,
  cursor?: AuditCursor,
  signal?: AbortSignal,
): Promise<AuditSearchPageDto> {
  const hasBothCursors = Boolean(cursor?.cursorAt && cursor?.cursorId);
  const res = await openapiRequest("/api/v1/platform/audit", "get", {
    query: {
      userId: filters.userId || undefined,
      entityType: filters.entityType || undefined,
      entityId: filters.entityId || undefined,
      action: filters.action || undefined,
      projectId: filters.projectId || undefined,
      from: filters.from || undefined,
      to: filters.to || undefined,
      cursorAt: hasBothCursors ? cursor?.cursorAt : undefined,
      cursorId: hasBothCursors ? cursor?.cursorId : undefined,
      limit: filters.limit ?? 50,
    },
    signal,
  });
  const raw = res.data as unknown as Partial<AuditSearchPageDto> | undefined;
  return {
    items: Array.isArray(raw?.items) ? raw.items : [],
    hasMore: Boolean(raw?.hasMore),
    nextCursorAt: raw?.nextCursorAt ?? null,
    nextCursorId: raw?.nextCursorId ?? null,
  };
}

export async function fetchRecordAuditHistory(
  entityType: string,
  entityId: string,
  cursor?: AuditCursor,
  signal?: AbortSignal,
): Promise<AuditSearchPageDto> {
  const hasBothCursors = Boolean(cursor?.cursorAt && cursor?.cursorId);
  const res = await openapiRequest(
    "/api/v1/platform/audit/records/{entityType}/{entityId}",
    "get",
    {
      pathParams: { entityType, entityId },
      query: {
        cursorAt: hasBothCursors ? cursor?.cursorAt : undefined,
        cursorId: hasBothCursors ? cursor?.cursorId : undefined,
        limit: 50,
      },
      signal,
    },
  );
  const raw = res.data as unknown as Partial<AuditSearchPageDto> | undefined;
  return {
    items: Array.isArray(raw?.items) ? raw.items : [],
    hasMore: Boolean(raw?.hasMore),
    nextCursorAt: raw?.nextCursorAt ?? null,
    nextCursorId: raw?.nextCursorId ?? null,
  };
}

export async function verifyAuditChain(
  body: AuditVerifyChainRequest,
): Promise<AuditChainVerifyResultDto> {
  const res = await openapiRequest("/api/v1/platform/audit/verify-chain", "post", {
    body,
    idempotent: true,
  });
  return res.data as unknown as AuditChainVerifyResultDto;
}
