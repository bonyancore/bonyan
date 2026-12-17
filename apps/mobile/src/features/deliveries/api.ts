import type { components } from '@contracts/openapi/v1';

import { apiRequest } from '@/core/api/client';
import { generateClientUuid } from '@/core/offline/outbox';

export type CreateGoodsReceiptRequest = components['schemas']['CreateGoodsReceiptRequest'];
export type CreateGoodsReceiptLine = components['schemas']['CreateGoodsReceiptLine'];
export type GoodsReceiptAttachmentRequest = components['schemas']['GoodsReceiptAttachmentRequest'];

export interface GoodsReceiptLineDetails {
  id: string;
  lineNo: number;
  purchaseOrderLineId: string;
  purchaseOrderLineNo: number;
  deliveredQty: number;
  acceptedQty: number;
  rejectedQty: number;
  unitCode: string;
  originalUnitCode: string | null;
  condition: string;
  rejectionReason: string | null;
  toleranceDecision: string;
  batchRef: string | null;
  expiryDate: string | null;
  note: string | null;
}

export interface GoodsReceiptAttachmentDetails {
  id: string;
  fileId: string;
  goodsReceiptLineId: string | null;
  kind: string;
  takenAt: string | null;
}

export interface GoodsReceiptDetails {
  id: string;
  grnNumber: string | null;
  clientRef: string;
  projectId: string;
  purchaseOrderId: string;
  purchaseOrderVersionId: string;
  supplierId: string;
  status: string;
  receiptDate: string;
  deliveryNoteNo: string | null;
  vehicleRef: string | null;
  receivedBy: string;
  reversalReason: string | null;
  rowVersion: number;
  lines: GoodsReceiptLineDetails[];
  attachments: GoodsReceiptAttachmentDetails[];
}

export interface GoodsReceiptListPage {
  items: GoodsReceiptDetails[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export async function listGoodsReceipts(
  projectId: string,
  purchaseOrderId?: string | null,
  signal?: AbortSignal,
): Promise<GoodsReceiptListPage> {
  const res = await apiRequest<GoodsReceiptListPage>('/api/v1/procurement/goods-receipts', {
    method: 'GET',
    query: {
      projectId,
      purchaseOrderId: purchaseOrderId ?? undefined,
      page: 1,
      pageSize: 50,
    },
    signal,
  });
  return res.data;
}

export async function createGoodsReceipt(
  input: CreateGoodsReceiptRequest,
  idempotencyKey = generateClientUuid(),
): Promise<GoodsReceiptDetails> {
  const res = await apiRequest<GoodsReceiptDetails>('/api/v1/procurement/goods-receipts', {
    method: 'POST',
    body: input,
    idempotencyKey,
  });
  return res.data;
}

export async function bulkCreateGoodsReceipts(
  inputs: CreateGoodsReceiptRequest[],
  idempotencyKey = generateClientUuid(),
): Promise<unknown> {
  const res = await apiRequest<unknown>('/api/v1/procurement/goods-receipts/:bulk', {
    method: 'POST',
    body: inputs,
    idempotencyKey,
  });
  return res.data;
}
