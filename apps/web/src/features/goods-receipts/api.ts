import { openapiRequest } from "@/lib/api/openapi";

export interface GoodsReceiptSummary {
  id: string;
  grnNumber: string | null;
  projectId: string;
  purchaseOrderId: string;
  supplierId: string;
  status: string;
  receiptDate: string;
  acceptedCount?: number;
}

export interface GoodsReceiptListPage {
  items: GoodsReceiptSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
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

export async function postGoodsReceipt(id: string, acceptOverReason?: string): Promise<GoodsReceiptSummary> {
  const res = await openapiRequest("/api/v1/procurement/goods-receipts/{id}/post", "post", {
    pathParams: { id },
    body: { acceptOverReason: acceptOverReason ?? null },
  });
  return res.data as unknown as GoodsReceiptSummary;
}
