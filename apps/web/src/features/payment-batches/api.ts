import { apiDownloadBlob } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";
import type { PaymentBatchStatus, PaymentStatus } from "./status";

export interface PaymentBatchSummary {
  id: string;
  batchNumber: string;
  projectId: string;
  currency: string;
  status: PaymentBatchStatus;
  totalAmount: number;
  approvalInstanceId: string | null;
  submittedAt: string | null;
  approvedAt: string | null;
  releasedAt: string | null;
  cancelReason: string | null;
}

export interface PaymentAllocationSummary {
  invoiceId: string;
  purchaseOrderId: string | null;
  cashAmount: number;
  paidExVatAmount: number;
  settledFraction: number;
  workPackageId: string | null;
}

export interface PaymentSummary {
  id: string;
  paymentNumber: string | null;
  supplierId: string;
  projectId: string;
  scheduledDate: string;
  amount: number;
  currency: string;
  method: string;
  status: PaymentStatus;
  bankAccountId: string | null;
  bankName: string | null;
  accountName: string | null;
  maskedIban: string | null;
  bankReference: string | null;
  executedDate: string | null;
  failureReason: string | null;
  reversalReason: string | null;
  allocations: PaymentAllocationSummary[];
}

export interface PaymentBatchDetail extends PaymentBatchSummary {
  payments: PaymentSummary[];
}

export interface PaymentBatchListPage {
  items: PaymentBatchSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export async function listPaymentBatches(
  params: { projectId: string; status?: string; supplierId?: string; purchaseOrderId?: string; scheduledFrom?: string; scheduledTo?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<PaymentBatchListPage> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches", "get", {
    query: params,
    signal,
  });
  const data = (res.data as unknown as PaymentBatchListPage) ?? { items: [], page: 1, pageSize: 50, totalCount: 0 };
  return data;
}

export async function submitPaymentBatch(id: string): Promise<PaymentBatchSummary> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/submit", "post", {
    pathParams: { id },
  });
  return res.data as unknown as PaymentBatchSummary;
}

export async function createPaymentBatch(body: {
  projectId: string;
  currency: string;
  payments: {
    supplierId: string;
    scheduledDate: string;
    method: string;
    allocations: { invoiceId: string; cashAmount: number }[];
  }[];
}): Promise<PaymentBatchSummary> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches", "post", {
    body: {
      projectId: body.projectId,
      currency: body.currency,
      payments: body.payments.map((p) => ({
        supplierId: p.supplierId,
        scheduledDate: p.scheduledDate,
        method: p.method,
        allocations: p.allocations.map((a) => ({ invoiceId: a.invoiceId, cashAmount: a.cashAmount })),
      })),
    },
  });
  return res.data as unknown as PaymentBatchSummary;
}

export async function cancelPaymentBatch(id: string, reason: string): Promise<PaymentBatchSummary> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/cancel", "post", {
    pathParams: { id },
    body: { reason },
  });
  return res.data as unknown as PaymentBatchSummary;
}

export async function releasePaymentBatch(id: string): Promise<PaymentBatchSummary> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/release", "post", {
    pathParams: { id },
  });
  return res.data as unknown as PaymentBatchSummary;
}

export async function getPaymentBatch(id: string, signal?: AbortSignal): Promise<PaymentBatchDetail> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as PaymentBatchDetail;
}

export async function executePayment(
  batchId: string,
  paymentId: string,
  executedDate: string,
  bankReference?: string,
): Promise<PaymentBatchDetail> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/payments/{paymentId}/execute", "post", {
    pathParams: { id: batchId, paymentId },
    body: { executedDate, bankReference: bankReference ?? null },
  });
  return res.data as unknown as PaymentBatchDetail;
}

export async function failPayment(batchId: string, paymentId: string, reason: string): Promise<PaymentBatchDetail> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/payments/{paymentId}/fail", "post", {
    pathParams: { id: batchId, paymentId },
    body: { reason },
  });
  return res.data as unknown as PaymentBatchDetail;
}

export async function reversePayment(batchId: string, paymentId: string, reason: string): Promise<PaymentBatchDetail> {
  const res = await openapiRequest("/api/v1/procurement/payment-batches/{id}/payments/{paymentId}/reverse", "post", {
    pathParams: { id: batchId, paymentId },
    body: { reason },
  });
  return res.data as unknown as PaymentBatchDetail;
}

export function downloadPaymentBatchBankFile(id: string) {
  return apiDownloadBlob(`/api/v1/procurement/payment-batches/${encodeURIComponent(id)}/bank-file`, {
    accept: "text/csv",
  });
}
