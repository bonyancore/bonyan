import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

export interface ReturnNoteLineDetail {
  id: string;
  lineNo: number;
  goodsReceiptLineId: string;
  purchaseOrderLineId: string;
  purchaseOrderLineNo: number;
  quantity: number;
  unitCode: string;
  unitPrice: number;
  lineAmount: number;
  note: string | null;
}

export interface ReturnNoteDetail {
  id: string;
  returnNumber: string | null;
  projectId: string;
  purchaseOrderId: string;
  goodsReceiptId: string;
  supplierId: string;
  status: string;
  returnDate: string;
  reason: string;
  comment: string | null;
  totalAmount: number;
  cancelReason: string | null;
  postedAt: string | null;
  rowVersion: number;
  lines: ReturnNoteLineDetail[];
}

export interface ReturnNoteListPage {
  items: ReturnNoteDetail[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export type CreateReturnNoteBody = RequestBodyFor<"/api/v1/procurement/return-notes", "post">;
export type UpdateReturnNoteBody = RequestBodyFor<"/api/v1/procurement/return-notes/{id}", "patch">;
export type CancelReturnNoteBody = RequestBodyFor<"/api/v1/procurement/return-notes/{id}/cancel", "post">;

export async function listReturnNotes(
  params: { projectId: string; goodsReceiptId?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<ReturnNoteListPage> {
  const res = await openapiRequest("/api/v1/procurement/return-notes", "get", {
    query: params,
    signal,
  });
  const data = res.data as unknown as ReturnNoteListPage | undefined;
  return data ?? { items: [], page: params.page ?? 1, pageSize: params.pageSize ?? 50, totalCount: 0 };
}

export async function getReturnNote(id: string, signal?: AbortSignal): Promise<ReturnNoteDetail> {
  const res = await openapiRequest("/api/v1/procurement/return-notes/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as ReturnNoteDetail;
}

export async function createReturnNote(body: CreateReturnNoteBody): Promise<ReturnNoteDetail> {
  const res = await openapiRequest("/api/v1/procurement/return-notes", "post", { body });
  return res.data as unknown as ReturnNoteDetail;
}

export async function updateReturnNote(id: string, body: UpdateReturnNoteBody): Promise<ReturnNoteDetail> {
  const res = await openapiRequest("/api/v1/procurement/return-notes/{id}", "patch", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as ReturnNoteDetail;
}

export async function postReturnNote(id: string): Promise<ReturnNoteDetail> {
  const res = await openapiRequest("/api/v1/procurement/return-notes/{id}/post", "post", {
    pathParams: { id },
  });
  return res.data as unknown as ReturnNoteDetail;
}

export async function cancelReturnNote(id: string, body: CancelReturnNoteBody): Promise<ReturnNoteDetail> {
  const res = await openapiRequest("/api/v1/procurement/return-notes/{id}/cancel", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as ReturnNoteDetail;
}
