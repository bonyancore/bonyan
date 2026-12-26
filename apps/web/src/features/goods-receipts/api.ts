import { openapiRequest } from "@/lib/api/openapi";
import type { GoodsReceiptStatus } from "./status";

export interface GoodsReceiptSummary {
  id: string;
  grnNumber: string | null;
  projectId: string;
  purchaseOrderId: string;
  supplierId: string;
  status: GoodsReceiptStatus;
  receiptDate: string;
  acceptedCount?: number;
}

export interface GoodsReceiptListPage {
  items: GoodsReceiptSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface GoodsReceiptLineDetail {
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

export interface GoodsReceiptAttachmentDetail {
  id: string;
  fileId: string;
  goodsReceiptLineId: string | null;
  kind: string;
  takenAt: string | null;
}

export interface GoodsReceiptDetail {
  id: string;
  grnNumber: string | null;
  clientRef: string;
  projectId: string;
  purchaseOrderId: string;
  purchaseOrderVersionId: string;
  supplierId: string;
  status: GoodsReceiptStatus;
  receiptDate: string;
  deliveryNoteNo: string | null;
  vehicleRef: string | null;
  receivedBy: string;
  reversalReason: string | null;
  rowVersion: number;
  lines: GoodsReceiptLineDetail[];
  attachments: GoodsReceiptAttachmentDetail[];
}

export async function getGoodsReceipt(id: string, signal?: AbortSignal): Promise<GoodsReceiptDetail> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as GoodsReceiptDetail;
}

export async function listGoodsReceipts(
  params: { projectId: string; purchaseOrderId?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<GoodsReceiptListPage> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts", "get", {
    query: params,
    signal,
  });
  const data = (res.data as unknown as GoodsReceiptListPage) ?? { items: [], page: 1, pageSize: 50, totalCount: 0 };
  return data;
}

export async function createGoodsReceipt(body: {
  projectId: string;
  purchaseOrderId: string;
  clientRef: string;
  receiptDate: string;
  receivedBy: string;
  deliveryNoteNo?: string;
  vehicleRef?: string;
  comment?: string;
  lines: {
    purchaseOrderLineId: string;
    purchaseOrderLineNo: number;
    deliveredQty: number;
    acceptedQty: number;
    rejectedQty: number;
    unitCode: string;
    condition: string;
    rejectionReason?: string;
    batchRef?: string;
    expiryDate?: string;
    note?: string;
  }[];
  attachments?: {
    fileId: string;
    lineNo: number | null;
    kind: string;
    takenAt?: string | null;
    gpsJson?: string | null;
  }[];
}): Promise<GoodsReceiptSummary> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts", "post", {
    body: {
      projectId: body.projectId,
      purchaseOrderId: body.purchaseOrderId,
      clientRef: body.clientRef,
      receiptDate: body.receiptDate,
      receivedBy: body.receivedBy,
      siteZoneId: null,
      deviceCapturedAt: null,
      deliveryNoteNo: body.deliveryNoteNo ?? null,
      vehicleRef: body.vehicleRef ?? null,
      comment: body.comment ?? null,
      lines: body.lines.map((l) => ({
        purchaseOrderLineId: l.purchaseOrderLineId,
        purchaseOrderLineNo: l.purchaseOrderLineNo,
        deliveredQty: l.deliveredQty,
        acceptedQty: l.acceptedQty,
        rejectedQty: l.rejectedQty,
        unitCode: l.unitCode,
        condition: l.condition,
        rejectionReason: l.rejectionReason ?? null,
        batchRef: l.batchRef ?? null,
        expiryDate: l.expiryDate ?? null,
        note: l.note ?? null,
      })),
      attachments: body.attachments?.map((a) => ({
        fileId: a.fileId,
        lineNo: a.lineNo,
        kind: a.kind,
        takenAt: a.takenAt ?? null,
        gpsJson: a.gpsJson ?? null,
      })) ?? null,
    },
  });
  return res.data as unknown as GoodsReceiptSummary;
}

export async function reverseGoodsReceipt(id: string, reason: string): Promise<GoodsReceiptSummary> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts/{id}/reverse", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as GoodsReceiptSummary;
}

export async function discardGoodsReceipt(id: string): Promise<GoodsReceiptSummary> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts/{id}/discard", "post", {
    pathParams: { id },
  });
  return res.data as unknown as GoodsReceiptSummary;
}

export async function postGoodsReceipt(id: string, acceptOverReason?: string): Promise<GoodsReceiptSummary> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts/{id}/post", "post", {
    pathParams: { id },
    body: { acceptOverReason: acceptOverReason ?? null },
  });
  return res.data as unknown as GoodsReceiptSummary;
}
