import { apiRequest } from '@/core/api/client';
import type { CreatePurchaseRequest, PurchaseRequestDetails } from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';
import { generateClientUuid } from '@/core/offline/outbox';

export interface RfqSummaryItem {
  id: string;
  rfqNumber: string;
  projectId: string;
  purchaseRequestId: string;
  title: string;
  status: string;
  deadlineAt: string;
}

export interface RfqListPage {
  items: RfqSummaryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface RfqQuoteSummary {
  quoteId: string;
  supplierId: string;
  supplierName?: string | null;
  currency: string;
  totalLandedAmount: number;
  creditDays: number;
  maxLeadTimeDays: number;
  isComplete: boolean;
  isLowestComplete?: boolean;
}

export interface RfqComparisonResponse {
  rfqId: string;
  rfqNumber?: string | null;
  status: string;
  isFrozen?: boolean;
  quotes: RfqQuoteSummary[];
}

export async function createPurchaseRequest(
  body: CreatePurchaseRequest,
  signal?: AbortSignal,
  idempotencyKey = generateClientUuid(),
): Promise<PurchaseRequestDetails> {
  const { data } = await openapiRequest<
    '/api/v1/procurement/purchase-requests',
    'post',
    PurchaseRequestDetails
  >('/api/v1/procurement/purchase-requests', 'post', {
    body,
    signal,
    idempotencyKey,
  });
  return data;
}

export async function submitPurchaseRequest(
  id: string,
  signal?: AbortSignal,
  idempotencyKey = generateClientUuid(),
): Promise<PurchaseRequestDetails> {
  const { data } = await openapiRequest<
    '/api/v1/procurement/purchase-requests/{id}/submit',
    'post',
    PurchaseRequestDetails
  >('/api/v1/procurement/purchase-requests/{id}/submit', 'post', {
    pathParams: { id },
    signal,
    idempotencyKey,
  });
  return data;
}

export async function fetchPurchaseRequestDetail(
  id: string,
  signal?: AbortSignal,
): Promise<PurchaseRequestDetails> {
  const { data } = await openapiRequest<
    '/api/v1/procurement/purchase-requests/{id}',
    'get',
    PurchaseRequestDetails
  >('/api/v1/procurement/purchase-requests/{id}', 'get', {
    pathParams: { id },
    signal,
  });
  return data;
}

export async function fetchProjectRfqs(
  projectId: string,
  signal?: AbortSignal,
): Promise<RfqListPage> {
  const res = await apiRequest<RfqListPage>('/api/v1/procurement/rfqs', {
    method: 'GET',
    query: { projectId, page: 1, pageSize: 25 },
    signal,
  });
  return res.data;
}

export async function fetchRfqComparison(
  rfqId: string,
  signal?: AbortSignal,
): Promise<RfqComparisonResponse> {
  const res = await apiRequest<RfqComparisonResponse>(
    `/api/v1/procurement/rfqs/${encodeURIComponent(rfqId)}/comparison`,
    { method: 'GET', signal },
  );
  return res.data;
}
