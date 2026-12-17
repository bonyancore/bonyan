import type { ApiResponse } from "@/lib/api/client";
import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

/**
 * Procurement — Purchase Orders.
 *
 * The Procurement endpoints do not publish response schemas in OpenAPI, so the
 * response shapes below are transcribed from
 * `Procurement.Contracts/Dtos/PurchaseOrders.cs`. Request bodies stay typed
 * off the generated contract.
 */

export interface PurchaseOrderDeliverySlot {
  plannedDate: string;
  plannedQuantity: number;
}

export interface PurchaseOrderLine {
  id: string;
  lineNo: number;
  purchaseRequestLineId: string | null;
  quoteLineId: string | null;
  materialId: string | null;
  description: string;
  quantity: number;
  unitCode: string;
  unitPrice: number;
  discountPct: number;
  vatRatePct: number;
  lineAmount: number;
  lineVatAmount: number;
  workPackageId: string;
  costCodeId: string;
  neededByDate: string;
  receiptRequired: boolean;
  leadTimeDays: number;
  schedule: PurchaseOrderDeliverySlot[];
}

export interface PurchaseOrderVersion {
  id: string;
  versionNo: number;
  status: string;
  orderDate: string;
  currency: string;
  paymentTermsCode: string | null;
  creditDays: number;
  fxRate: number;
  headerDiscountAmount: number;
  transportAmount: number;
  transportVatRatePct: number;
  subtotalAmount: number;
  vatAmount: number;
  totalAmount: number;
  baseTotalAmount: number;
  otherChargesAmount: number;
  budgetDecision: string;
  changeReason: string | null;
  approvedBy: string | null;
  approvedAt: string | null;
  lines: PurchaseOrderLine[];
}

export interface PurchaseOrder {
  id: string;
  poNumber: string;
  projectId: string;
  supplierId: string;
  origin: string;
  sourcePurchaseRequestId?: string | null;
  sourceRfqId?: string | null;
  sourceQuoteId?: string | null;
  status: string;
  currentVersionNo: number;
  pendingVersionNo: number | null;
  approvalInstanceId: string | null;
  issuedAt: string | null;
  issuedBy: string | null;
  cancelReason: string | null;
  rowVersion: number;
  versions: PurchaseOrderVersion[];
}

export interface PurchaseOrderListPage {
  items: PurchaseOrder[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface SupplierSummary {
  partyId: string;
  partyNo: string;
  nameAr: string | null;
  nameEn: string | null;
  partyStatus: string;
  status: string;
}

export type CreatePurchaseOrderBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders", "post">;
export type CancelPurchaseOrderBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders/{id}/cancel", "post">;
export type CreatePurchaseOrderAmendmentBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders/{id}/amendments", "post">;
export type ReplacePurchaseOrderAmendmentBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders/{id}/amendments/current", "put">;

export function listPurchaseOrders(
  projectId: string,
  params?: { supplierId?: string; status?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<ApiResponse<PurchaseOrderListPage>> {
  return openapiRequest("/api/v1/procurement/purchase-orders", "get", {
    query: { projectId, ...params },
    signal,
  }) as unknown as Promise<ApiResponse<PurchaseOrderListPage>>;
}

export function getPurchaseOrder(id: string, signal?: AbortSignal): Promise<ApiResponse<PurchaseOrder>> {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}", "get", {
    pathParams: { id },
    signal,
  }) as unknown as Promise<ApiResponse<PurchaseOrder>>;
}

export function createPurchaseOrder(body: CreatePurchaseOrderBody) {
  return openapiRequest("/api/v1/procurement/purchase-orders", "post", { body });
}

export function submitPurchaseOrder(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/submit", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function issuePurchaseOrder(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/issue", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function cancelPurchaseOrder(id: string, body: CancelPurchaseOrderBody, ifMatch: string) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/cancel", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function createPurchaseOrderAmendment(
  id: string,
  body: CreatePurchaseOrderAmendmentBody,
  ifMatch: string,
) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/amendments", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function replacePurchaseOrderAmendment(
  id: string,
  body: ReplacePurchaseOrderAmendmentBody,
  ifMatch: string,
) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/amendments/current", "put", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function listSuppliers(status?: string, q?: string, signal?: AbortSignal): Promise<ApiResponse<SupplierSummary[]>> {
  return openapiRequest("/api/v1/procurement/suppliers", "get", {
    query: { status, q },
    signal,
  }) as unknown as Promise<ApiResponse<SupplierSummary[]>>;
}
