import { apiRequest } from '@/core/api/client';

export interface ForecastInflowSource {
  receivableId: string;
  sourceType: string;
  sourceId: string;
  confidence: string;
  probabilityPct: number;
  amount: number;
  expectedInflow: number;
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
}

export interface CashForecastView {
  projectId: string;
  startWeek: string;
  weeks: number;
  positions: WeeklyCashPosition[];
  lowestBalance: number;
  deficitWeeks: number;
  generatedAt: string;
  openingBalance: number;
  openingBalanceSource: string;
  warnings: string[];
  conservativeMinBalance: number;
  conservativeFirstShortfallWeek: string | null;
  conservativeDeficitAmount: number | null;
  lastRefreshedAt?: string | null;
}

export interface PayableDto {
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
  status: string;
  plannedPayDate: string | null;
  proposedPayDate: string | null;
  paid: boolean;
  paidDate: string | null;
  paidAmountBase: number | null;
  notes: string | null;
  rowVersion: number;
}

export interface ReceivableDto {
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
  rowVersion: number;
}

export interface CashListEnvelope<T> {
  items: T[];
  hasMore: boolean;
}

export interface LedgerMeasureRow {
  measure: 'committed' | 'accrued' | 'invoiced' | 'paid' | string;
  amountBase: number;
  entryCount: number;
}

export interface LedgerCategoryRow {
  category: string | null;
  measure: string;
  amountBase: number;
  entryCount: number;
}

export interface CostLedgerSummary {
  projectId: string;
  periodId: string | null;
  currency: string;
  byMeasure: LedgerMeasureRow[];
  byCategory: LedgerCategoryRow[];
  openCommitment: number;
  accruedNotPaid: number;
}

export async function fetchCashForecast(
  projectId: string,
  weeks = 13,
  signal?: AbortSignal,
): Promise<CashForecastView> {
  const res = await apiRequest<CashForecastView>('/api/v1/cash/forecast', {
    method: 'GET',
    query: { projectId, weeks },
    signal,
  });
  return res.data;
}

export async function fetchPayables(
  projectId?: string | null,
  signal?: AbortSignal,
): Promise<CashListEnvelope<PayableDto>> {
  const res = await apiRequest<CashListEnvelope<PayableDto>>('/api/v1/cash/payables', {
    method: 'GET',
    query: { projectId: projectId ?? undefined, paidOnly: false, pageSize: 25 },
    signal,
  });
  return res.data;
}

export async function fetchReceivables(
  projectId?: string | null,
  signal?: AbortSignal,
): Promise<CashListEnvelope<ReceivableDto>> {
  const res = await apiRequest<CashListEnvelope<ReceivableDto>>('/api/v1/cash/receivables', {
    method: 'GET',
    query: { projectId: projectId ?? undefined, receivedOnly: false, pageSize: 25 },
    signal,
  });
  return res.data;
}

export async function fetchCostLedgerSummary(
  projectId: string,
  signal?: AbortSignal,
): Promise<CostLedgerSummary> {
  const res = await apiRequest<CostLedgerSummary>('/api/v1/cost/ledger/summary', {
    method: 'GET',
    query: { projectId },
    signal,
  });
  return res.data;
}
