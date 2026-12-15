import { openapiRequest } from "@/lib/api/openapi";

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
  status: string;
}

export interface SupplierInvoiceListPage {
  items: SupplierInvoiceSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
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

export async function rematchSupplierInvoice(id: string): Promise<SupplierInvoiceSummary> {
  const res = await openapiRequest("/api/v1/procurement/supplier-invoices/{id}/rematch", "post", {
    pathParams: { id },
  });
  return res.data as unknown as SupplierInvoiceSummary;
}
