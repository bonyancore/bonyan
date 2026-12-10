import type { CreatePurchaseRequest, PurchaseRequestDetails } from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export async function createPurchaseRequest(
  body: CreatePurchaseRequest,
  signal?: AbortSignal,
): Promise<PurchaseRequestDetails> {
  const { data } = await openapiRequest<
    '/api/v1/procurement/purchase-requests',
    'post',
    PurchaseRequestDetails
  >('/api/v1/procurement/purchase-requests', 'post', { body, signal });
  return data;
}

export async function submitPurchaseRequest(
  id: string,
  signal?: AbortSignal,
): Promise<PurchaseRequestDetails> {
  const { data } = await openapiRequest<
    '/api/v1/procurement/purchase-requests/{id}/submit',
    'post',
    PurchaseRequestDetails
  >('/api/v1/procurement/purchase-requests/{id}/submit', 'post', {
    pathParams: { id },
    signal,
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
