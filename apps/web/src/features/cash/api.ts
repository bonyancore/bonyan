import { apiRequest } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";

export interface Receivable {
  id: string;
  projectId: string;
  sourceType: string;
  sourceId: string;
  sourceVersion: number;
  sourceParentId?: string | null;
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

export function listReceivables(params: { projectId?: string; receivedOnly?: boolean; pageSize?: number }, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/receivables", "get", {
    query: { projectId: params.projectId, receivedOnly: params.receivedOnly, pageSize: params.pageSize ?? 50 } as never,
    signal,
  });
}

export function markReceivableReceived(
  id: string,
  receivedDate: string,
  receivedAmountBase: number,
  notes?: string,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/cash/receivables/{id}/mark-received", "patch", {
    pathParams: { id },
    body: { receivedDate, receivedAmountBase, notes } as never,
    signal,
  });
}

export interface ReceivableReceipt {
  id: string;
  receivableId: string;
  receivedDate: string;
  amountBase: number;
  actorId: string;
  notes: string | null;
  occurredAt: string;
}

export async function listReceivableHistory(
  id: string,
  signal?: AbortSignal,
): Promise<ReceivableReceipt[]> {
  const res = await apiRequest<ReceivableReceipt[]>(
    `/api/v1/cash/receivables/${id}/history`,
    { signal },
  );
  return res.data ?? [];
}

export interface ForecastInflowSource {
  receivableId: string;
  sourceType: string;
  sourceId: string;
  confidence: string;
  probabilityPct: number;
  amount: number;
  expectedInflow: number;
}

export interface ForecastOutflowSource {
  payableId: string;
  sourceType: string;
  sourceId: string;
  dueDate: string;
  amount: number;
}

export interface WeeklyCashPosition {
  weekNumber: number;
  weekStarting: string;
  openingBalance: number;
  expectedInflows: number;
  expectedOutflows: number;
  closingBalance: number;
  shortfallProbability: number;
  isShortfall: boolean;
  conservativeClosingBalance: number;
  isConservativeShortfall: boolean;
  inflowSources: ForecastInflowSource[];
  deficitReasons: string[];
  outflowSources?: ForecastOutflowSource[] | null;
}

export interface CashForecast {
  projectId: string;
  startWeek: string;
  weeks: number;
  positions: WeeklyCashPosition[];
  lowestBalance: number;
  deficitWeeks: number;
  generatedAt: string;
  openingBalance?: number;
  openingBalanceSource?: string;
  warnings?: string[] | null;
  conservativeMinBalance?: number;
  conservativeFirstShortfallWeek?: string | null;
  conservativeDeficitAmount?: number | null;
}

export function getCashForecast(params: { projectId: string; weeks?: number; floorAmount?: number; startWeek?: string }, signal?: AbortSignal): Promise<CashForecast> {
  return openapiRequest("/api/v1/cash/forecast", "get", {
    query: { projectId: params.projectId, weeks: params.weeks ?? 13, floorAmount: params.floorAmount ?? 0, startWeek: params.startWeek } as never,
    signal,
  }).then((res) => res.data as unknown as CashForecast);
}

export function listPayables(params: { projectId?: string; paidOnly?: boolean; pageSize?: number }, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/payables", "get", {
    query: { projectId: params.projectId, paidOnly: params.paidOnly, pageSize: params.pageSize ?? 50 } as never,
    signal,
  });
}

export function markPayablePaid(id: string, paidDate: string, paidAmountBase: number, signal?: AbortSignal) {
  return openapiRequest("/api/v1/cash/payables/{id}/mark-paid", "patch", {
    pathParams: { id },
    body: { paidDate, paidAmountBase } as never,
    signal,
  });
}

export interface PayablePlanAuditEntry {
  id: string;
  action: string;
  priority: number;
  proposedPayDate: string | null;
  plannedPayDate: string | null;
  reason: string | null;
  actorId: string;
  createdAt: string;
}

export async function getPayableHistory(
  id: string,
  signal?: AbortSignal,
): Promise<PayablePlanAuditEntry[]> {
  const res = await apiRequest<PayablePlanAuditEntry[]>(
    `/api/v1/cash/payables/${id}/history`,
    { signal },
  );
  return res.data ?? [];
}