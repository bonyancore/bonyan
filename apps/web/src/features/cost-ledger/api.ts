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