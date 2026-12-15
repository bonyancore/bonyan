import { openapiRequest } from "@/lib/api/openapi";

export interface Receivable {
  id: string;
  projectId: string;
  sourceType: string;
  sourceId: string;
  sourceVersion: number;
  expectedDate: string;
  amountBase: number;
  currency: string;
  probabilityPct: number;
  confidence: string;
  received: boolean;
  receivedDate: string | null;
  receivedAmountBase: number | null;
  notes: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: number;
}

export interface Payable {
  id: string;
  projectId: string;
  sourceType: string;
  sourceId: string;
  sourceVersion: number;
  dueDate: string;
  amountBase: number;
  currency: string;
  priority: number;
  paymentTerms: string | null;
  paid: boolean;
  paidDate: string | null;
  paidAmountBase: number | null;
  notes: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: number;
}

export interface ReceivableList { items: Receivable[]; hasMore: boolean; }
export interface PayableList { items: Payable[]; hasMore: boolean; }

export function listReceivables(params: { projectId?: string; receivedOnly?: boolean; pageSize?: number }, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/receivables", "get", {
    query: { projectId: params.projectId, receivedOnly: params.receivedOnly, pageSize: params.pageSize ?? 50 } as never,
    signal,
  });
}

export function getReceivable(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/receivables/{id}", "get", { pathParams: { id }, signal });
}

export function markReceivableReceived(id: string, receivedDate: string, receivedAmountBase: number, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/receivables/{id}/mark-received", "patch", {
    pathParams: { id },
    body: { receivedDate, receivedAmountBase } as never,
    signal,
  });
}

export function listPayables(params: { projectId?: string; paidOnly?: boolean; pageSize?: number }, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/payables", "get", {
    query: { projectId: params.projectId, paidOnly: params.paidOnly, pageSize: params.pageSize ?? 50 } as never,
    signal,
  });
}

export function getPayable(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/payables/{id}", "get", { pathParams: { id }, signal });
}

export function markPayablePaid(id: string, paidDate: string, paidAmountBase: number, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/payables/{id}/mark-paid", "patch", {
    pathParams: { id },
    body: { paidDate, paidAmountBase } as never,
    signal,
  });
}