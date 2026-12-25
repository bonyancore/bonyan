import { openapiRequest } from "@/lib/api/openapi";

export interface LedgerEntry {
  id: string;
  projectId: string;
  workPackageId: string | null;
  costCodeId: string | null;
  costCategory: string | null;
  measure: string;
  entryKind: string;
  amount: number;
  currency: string;
  fxRate: number;
  amountBase: number;
  vatAmountBase: number;
  postingDate: string;
  originalPostingDate: string | null;
  isLatePosting: boolean;
  periodId: string;
  sourceType: string;
  sourceId: string;
  sourceLineId: string | null;
  sourceVersion: number;
  postingKey: string;
  reversesEntryId: string | null;
  groupId: string | null;
  reason: string | null;
}

export interface LedgerEntryPage {
  items: LedgerEntry[];
  nextCursor: string | null;
}

export interface LedgerMeasureRow {
  measure: string;
  amountBase: number;
  entryCount: number;
}

export interface LedgerCategoryRow {
  category: string | null;
  measure: string;
  amountBase: number;
  entryCount: number;
}

export interface LedgerSummary {
  projectId: string;
  periodId: string | null;
  currency: string;
  byMeasure: LedgerMeasureRow[];
  byCategory: LedgerCategoryRow[];
  openCommitment: number;
  accruedNotPaid: number;
}

export interface LedgerUnallocatedRow {
  costCategory: string | null;
  measure: string;
  amountBase: number;
  entryCount: number;
}

export interface LedgerUnallocated {
  projectId: string;
  periodId: string | null;
  rows: LedgerUnallocatedRow[];
}

export function listLedgerEntries(params: {
  projectId?: string;
  workPackageId?: string;
  costCodeId?: string;
  measure?: string;
  periodId?: string;
  from?: string;
  to?: string;
  limit?: number;
  cursor?: string;
}, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cost/ledger", "get", {
    query: params as never,
    signal,
  });
}

export function getLedgerSummary(projectId: string, periodId?: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cost/ledger/summary", "get", {
    query: { projectId, periodId } as never,
    signal,
  });
}

export function getLedgerUnallocated(projectId: string, periodId?: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cost/ledger/unallocated", "get", {
    query: { projectId, periodId } as never,
    signal,
  });
}

export interface PostingSuspenseItem {
  id: string;
  projectId?: string | null;
  sourceType?: string | null;
  sourceId?: string | null;
  errorCode?: string | null;
  errorMessage?: string | null;
  status?: string | null;
  createdAt?: string | null;
}

export async function createManualAccrual(body: {
  projectId: string;
  workPackageId: string | null;
  costCodeId: string | null;
  amount: number;
  currency: string;
  fxRate: number | null;
  postingDate: string;
  reason: string;
}): Promise<LedgerEntry> {
  const res = await openapiRequest("/api/v1/cost/ledger/manual-accruals", "post", {
    body,
  });
  return res.data as unknown as LedgerEntry;
}

export async function reclassifyLedgerEntry(
  id: string,
  body: {
    targetWorkPackageId: string | null;
    targetCostCodeId: string | null;
    reason: string;
  },
): Promise<LedgerEntry> {
  const res = await openapiRequest("/api/v1/cost/ledger/{id}/reclassify", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as LedgerEntry;
}

export async function listPostingSuspense(
  projectId?: string,
  signal?: AbortSignal,
): Promise<PostingSuspenseItem[]> {
  const res = await openapiRequest("/api/v1/cost/posting-suspense", "get", {
    query: projectId ? ({ projectId } as never) : undefined,
    signal,
  });
  const raw = res.data as unknown as PostingSuspenseItem[] | { items?: PostingSuspenseItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function replayPostingSuspense(id: string): Promise<void> {
  await openapiRequest("/api/v1/cost/posting-suspense/{id}/replay", "post", {
    pathParams: { id },
  });
}