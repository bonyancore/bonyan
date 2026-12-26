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

export interface ForecastSettings {
  openingBalanceAmount: number;
  currency?: string | null;
  openingBalanceDate?: string | null;
}

export async function getForecastSettings(
  projectId: string,
  signal?: AbortSignal,
): Promise<ForecastSettings> {
  const res = await openapiRequest("/api/v1/cash/forecast/settings", "get", {
    query: { projectId },
    signal,
  });
  return (res.data as unknown as ForecastSettings) ?? { openingBalanceAmount: 0 };
}

export async function updateForecastSettings(
  projectId: string,
  body: {
    openingBalanceAmount: number;
    currency?: string | null;
    openingBalanceDate?: string | null;
  },
): Promise<ForecastSettings> {
  const res = await openapiRequest("/api/v1/cash/forecast/settings", "put", {
    query: { projectId },
    body,
  });
  return (res.data as unknown as ForecastSettings) ?? body;
}

export interface CashCommitment {
  id: string;
  projectId: string;
  counterpartyName: string;
  referenceNumber?: string | null;
  amount: number;
  currency: string;
  expectedDate: string;
  status: string;
  notes?: string | null;
}

export async function listCommitments(
  projectId?: string,
  signal?: AbortSignal,
): Promise<CashCommitment[]> {
  const res = await openapiRequest("/api/v1/cash/commitments", "get", {
    query: projectId ? ({ projectId } as never) : undefined,
    signal,
  });
  const raw = res.data as unknown as CashCommitment[] | { items?: CashCommitment[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function createCommitment(body: {
  projectId: string;
  counterpartyName: string;
  amount: number;
  currency: string;
  expectedDate: string;
  referenceNumber?: string | null;
  notes?: string | null;
}): Promise<CashCommitment> {
  const res = await openapiRequest("/api/v1/cash/commitments", "post", { body });
  return res.data as unknown as CashCommitment;
}

export async function settleCommitment(id: string, amount: number): Promise<void> {
  await openapiRequest("/api/v1/cash/commitments/{id}/settle", "post", {
    pathParams: { id },
    body: { amount },
  });
}

export async function cancelCommitment(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/commitments/{id}/cancel", "post", { pathParams: { id } });
}

export interface PlannedCashItem {
  id: string;
  projectId?: string | null;
  direction: string;
  category: string;
  label: string;
  expectedDate: string;
  amount: number;
  currency: string;
  confidence: string;
  status: string;
  notes?: string | null;
}

export async function listPlannedItems(
  projectId?: string,
  signal?: AbortSignal,
): Promise<PlannedCashItem[]> {
  const res = await openapiRequest("/api/v1/cash/planned-items", "get", {
    query: projectId ? ({ projectId } as never) : undefined,
    signal,
  });
  const raw = res.data as unknown as PlannedCashItem[] | { items?: PlannedCashItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function createPlannedItem(body: {
  direction: string;
  category: string;
  label: string;
  expectedDate: string;
  amount: number;
  currency: string;
  confidence: string;
  projectId?: string | null;
  notes?: string | null;
}): Promise<PlannedCashItem> {
  const res = await openapiRequest("/api/v1/cash/planned-items", "post", { body });
  return res.data as unknown as PlannedCashItem;
}

export async function realizePlannedItem(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/planned-items/{id}/realize", "post", { pathParams: { id } });
}

export async function cancelPlannedItem(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/planned-items/{id}/cancel", "post", { pathParams: { id } });
}

export interface Cheque {
  id: string;
  direction: string;
  chequeNumber: string;
  bankName: string;
  counterpartyName: string;
  amount: number;
  currency: string;
  issueDate: string;
  dueDate: string;
  status: string;
  projectId?: string | null;
}

export async function listCheques(
  projectId?: string,
  signal?: AbortSignal,
): Promise<Cheque[]> {
  const res = await openapiRequest("/api/v1/cash/cheques", "get", {
    query: projectId ? ({ projectId } as never) : undefined,
    signal,
  });
  const raw = res.data as unknown as Cheque[] | { items?: Cheque[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function createCheque(body: {
  direction: string;
  chequeNumber: string;
  bankName: string;
  counterpartyName: string;
  amount: number;
  currency: string;
  issueDate: string;
  dueDate: string;
  projectId?: string | null;
}): Promise<Cheque> {
  const res = await openapiRequest("/api/v1/cash/cheques", "post", { body });
  return res.data as unknown as Cheque;
}

export async function depositCheque(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/cheques/{id}/deposit", "post", { pathParams: { id }, body: {} });
}

export async function clearCheque(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/cheques/{id}/clear", "post", { pathParams: { id }, body: {} });
}

export async function bounceCheque(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/cheques/{id}/bounce", "post", { pathParams: { id }, body: {} });
}

export async function cancelCheque(id: string): Promise<void> {
  await openapiRequest("/api/v1/cash/cheques/{id}/cancel", "post", { pathParams: { id }, body: {} });
}

export interface AgingBucket {
  label?: string | null;
  bucket?: string | null;
  amount?: number | null;
  totalAmount?: number | null;
  count?: number | null;
}

export interface ReceivablesAgingReport {
  asOf?: string | null;
  total?: number | null;
  currency?: string | null;
  buckets?: AgingBucket[] | null;
  current?: number | null;
  days1To30?: number | null;
  days31To60?: number | null;
  days61To90?: number | null;
  over90?: number | null;
}

export async function getReceivablesAging(
  projectId?: string,
  signal?: AbortSignal,
): Promise<ReceivablesAgingReport> {
  const res = await openapiRequest("/api/v1/cash/aging/receivables", "get", {
    query: projectId ? ({ projectId } as never) : undefined,
    signal,
  });
  return (res.data as unknown as ReceivablesAgingReport) ?? {};
}

export async function proposePayable(
  id: string,
  body: {
    priority?: number | null;
    proposedPayDate?: string | null;
    plannedPayReason?: string | null;
  },
): Promise<void> {
  await openapiRequest("/api/v1/cash/payables/{id}/propose", "patch", {
    pathParams: { id },
    body: {
      priority: body.priority ?? null,
      proposedPayDate: body.proposedPayDate ?? null,
      plannedPayReason: body.plannedPayReason ?? null,
      confirm: false,
      reject: false,
    },
  });
}

export async function planPayable(
  id: string,
  body: {
    priority?: number | null;
    plannedPayDate?: string | null;
    plannedPayReason?: string | null;
    confirm?: boolean;
    reject?: boolean;
  },
): Promise<void> {
  await openapiRequest("/api/v1/cash/payables/{id}/plan", "patch", {
    pathParams: { id },
    body: {
      priority: body.priority ?? null,
      plannedPayDate: body.plannedPayDate ?? null,
      plannedPayReason: body.plannedPayReason ?? null,
      confirm: body.confirm ?? true,
      reject: body.reject ?? false,
    },
  });
}

export async function createPaymentProposal(body: {
  projectId: string;
  label: string;
  currency: string;
  proposedDate: string;
  items: {
    payableId: string;
    proposedAmount: number;
    proposedPayDate: string;
    priority: number;
  }[];
  notes?: string | null;
}): Promise<void> {
  await openapiRequest("/api/v1/cash/payment-proposals", "post", { body });
}