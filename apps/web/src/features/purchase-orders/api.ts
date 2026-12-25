import { apiDownloadBlob, apiRequest, type ApiResponse } from "@/lib/api/client";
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
  return apiRequest<PurchaseOrderListPage>("/api/v1/procurement/purchase-orders", {
    method: "GET",
    query: { projectId, ...params },
    signal,
  });
}

export function getPurchaseOrder(id: string, signal?: AbortSignal): Promise<ApiResponse<PurchaseOrder>> {
  return apiRequest<PurchaseOrder>(`/api/v1/procurement/purchase-orders/${encodeURIComponent(id)}`, {
    method: "GET",
    signal,
  });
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

export type ReplacePurchaseOrderDraftBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders/{id}/draft", "put">;

export function replacePurchaseOrderDraft(
  id: string,
  body: ReplacePurchaseOrderDraftBody,
  ifMatch: string,
) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/draft", "put", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function listSuppliers(status?: string, q?: string, signal?: AbortSignal): Promise<ApiResponse<SupplierSummary[]>> {
  return apiRequest<SupplierSummary[]>("/api/v1/procurement/suppliers", {
    method: "GET",
    query: { status, q },
    signal,
  });
}

export function acknowledgePurchaseOrder(id: string) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/acknowledge", "post", {
    pathParams: { id },
  });
}

export type ShortClosePurchaseOrderBody =
  RequestBodyFor<"/api/v1/procurement/purchase-orders/{id}/short-close", "post">;

export function shortClosePurchaseOrder(
  id: string,
  body: ShortClosePurchaseOrderBody,
  ifMatch: string,
) {
  return openapiRequest("/api/v1/procurement/purchase-orders/{id}/short-close", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function downloadPurchaseOrderPdf(id: string, lang: "ar" | "en") {
  return apiDownloadBlob(`/api/v1/procurement/purchase-orders/${encodeURIComponent(id)}/pdf`, {
    query: { lang },
    accept: "application/pdf",
  });
}
