import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";
import type { SupplierInvoiceStatus } from "./status";

export interface SupplierInvoiceSummary {
  id: string;
  invoiceNumber: string | null;
  supplierInvoiceNumber: string;
  projectId: string;
  supplierId: string;
  purchaseOrderId: string;
  invoiceDate: string;
  currency: string;
  totalAmount: number;
  amountPaid: number;
  status: SupplierInvoiceStatus;
}

export interface SupplierInvoiceListPage {
  items: SupplierInvoiceSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface SupplierInvoiceLineDetail {
  id: string;
  lineNo: number;
  purchaseOrderLineId: string;
  purchaseOrderLineNo: number;
  description: string;
  quantity: number;
  unitCode: string;
  unitPrice: number;
  originalUnitCode: string | null;
  conversionFactor: number;
  taxRatePct: number;
  lineAmount: number;
  taxAmount: number;
  matchResult: string;
  matchableQuantity: number;
  quantityVariance: number;
  priceVariancePct: number | null;
  amountVariance: number;
  accruedAmountMatched: number;
}

export interface SupplierInvoiceDetail {
  id: string;
  invoiceNumber: string | null;
  supplierInvoiceNumber: string;
  projectId: string;
  supplierId: string;
  purchaseOrderId: string;
  purchaseOrderVersionId: string | null;
  invoiceDate: string;
  dueDate: string;
  currency: string;
  subtotalAmount: number;
  taxAmount: number;
  printedGrossAmount: number;
  deductionAmount: number;
  totalAmount: number;
  amountPaid: number;
  status: SupplierInvoiceStatus;
  disputeReason: string | null;
  holdReason: string | null;
  approvalInstanceId: string | null;
  rowVersion: number;
  lines: SupplierInvoiceLineDetail[];
}

export async function getSupplierInvoice(id: string, signal?: AbortSignal): Promise<SupplierInvoiceDetail> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as SupplierInvoiceDetail;
}

export async function listSupplierInvoices(
  params: { projectId: string; purchaseOrderId?: string; status?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<SupplierInvoiceListPage> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices", "get", {
    query: params,
    signal,
  });
  const data = (res.data as unknown as SupplierInvoiceListPage) ?? { items: [], page: 1, pageSize: 50, totalCount: 0 };
  return data;
}

export async function createSupplierInvoice(body: {
  projectId: string;
  purchaseOrderId: string;
  supplierInvoiceNumber: string;
  invoiceDate: string;
  currency: string;
  deductionAmount: number;
  comment?: string;
  printedGrossAmount?: number;
  lines: {
    purchaseOrderLineId: string;
    purchaseOrderLineNo: number;
    description?: string;
    quantity: number;
    unitCode: string;
    unitPrice: number;
    taxRatePct: number;
  }[];
}): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices", "post", {
    body: {
      projectId: body.projectId,
      purchaseOrderId: body.purchaseOrderId,
      supplierInvoiceNumber: body.supplierInvoiceNumber,
      invoiceDate: body.invoiceDate,
      currency: body.currency,
      deductionAmount: body.deductionAmount,
      withholdingRatePct: 0,
      stampAmount: 0,
      comment: body.comment ?? null,
      printedGrossAmount: body.printedGrossAmount ?? null,
      lines: body.lines.map((l) => ({
        purchaseOrderLineId: l.purchaseOrderLineId,
        purchaseOrderLineNo: l.purchaseOrderLineNo,
        description: l.description ?? null,
        quantity: l.quantity,
        unitCode: l.unitCode,
        unitPrice: l.unitPrice,
        taxRatePct: l.taxRatePct,
      })),
    },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function disputeSupplierInvoice(id: string, reason: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/disputes", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function approveSupplierInvoice(id: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/approve-for-payment", "post", {
    pathParams: { id },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function postSupplierInvoice(id: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/post", "post", {
    pathParams: { id },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function holdSupplierInvoice(id: string, reason: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/hold", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function releaseHoldSupplierInvoice(id: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/release-hold", "post", {
    pathParams: { id },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function rejectSupplierInvoice(id: string, reason: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/reject", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function cancelSupplierInvoice(id: string, reason: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/cancel", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function rematchSupplierInvoice(id: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/rematch", "post", {
    pathParams: { id },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export type UpdateSupplierInvoiceRequestBody = RequestBodyFor<
  "/api/v1/procurement/supplier-invoices/{id}",
  "patch"
>;

export async function updateSupplierInvoice(
  id: string,
  body: UpdateSupplierInvoiceRequestBody,
): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}", "patch", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function getSupplierInvoiceMatchResult(
  id: string,
  signal?: AbortSignal,
): Promise<SupplierInvoiceLineDetail[]> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/match-result", "get", {
    pathParams: { id },
    signal,
  });
  return (res.data as unknown as SupplierInvoiceLineDetail[]) ?? [];
}

export async function acceptSupplierInvoiceVariance(
  id: string,
  note: string,
): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/accept-variance", "post", {
    pathParams: { id },
    body: { note },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function resolveSupplierInvoiceDispute(
  id: string,
  resolution: string,
): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/resolve-dispute", "post", {
    pathParams: { id },
    body: { resolution },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export type SupplierInvoiceAdjustmentBody = RequestBodyFor<
  "/api/v1/procurement/supplier-invoices/{id}/credit-notes",
  "post"
>;

export async function createSupplierInvoiceCreditNote(
  id: string,
  body: SupplierInvoiceAdjustmentBody,
): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/credit-notes", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as SupplierInvoiceSummary;
}

export async function createSupplierInvoiceDebitNote(
  id: string,
  body: SupplierInvoiceAdjustmentBody,
): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/debit-notes", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as SupplierInvoiceSummary;
}
