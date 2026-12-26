import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

/**
 * Procurement — Purchase Requests.
 *
 * The Procurement endpoints do not publish response schemas in OpenAPI, so the
 * response shapes below are transcribed from
 * `Procurement.Contracts/Dtos/PurchaseRequests.cs`. Request bodies stay typed
 * off the generated contract.
 *
 * The backend exposes create, read-by-id, submit and (since 2026-12-17) a list
 * endpoint with project/status/priority/date/search/pagination filters.
 */

export interface PurchaseRequestLineDetails {
  id: string;
  workPackageId: string | null;
  costCodeId: string | null;
  materialId: string | null;
  itemDescription: string;
  quantity: number;
  unitCode: string;
  neededByDate: string | null;
  /** Omitted by the backend when the caller is not authorized to see pricing. */
  estimatedUnitPrice: number | null;
  zoneId: string | null;
  sourcingRoute?: string | null;
}

export interface PurchaseRequestAttachment {
  id: string;
  fileName: string;
  url: string | null;
  uploadedAt: string;
  uploadedBy: string | null;
}

export interface PurchaseRequestActivity {
  id: string;
  action: string;
  at: string;
  actorId: string | null;
  note: string | null;
}

export interface PurchaseRequestDetails {
  id: string;
  prNumber: string | null;
  projectId: string;
  siteRequestId: string | null;
  status: string;
  requestedBy: string | null;
  priority: string | null;
  notes: string | null;
  currency: string | null;
  estimatedAmount: number | null;
  approvalInstanceId: string | null;
  budgetStatus: string | null;
  sourcingRoute?: string | null;
  rejectionReason: string | null;
  rowVersion: number;
  lines: PurchaseRequestLineDetails[];
  attachments?: PurchaseRequestAttachment[] | null;
  activity?: PurchaseRequestActivity[] | null;
}

export interface PurchaseRequestSummary {
  id: string;
  prNumber: string | null;
  projectId: string;
  status: string;
  priority: string | null;
  currency: string | null;
  estimatedAmount: number | null;
  approvalInstanceId: string | null;
  rowVersion: number;
  requestedBy: string | null;
  siteRequestId: string | null;
  neededByDate: string | null;
  workPackageId: string | null;
  costCodeId: string | null;
}

export interface PurchaseRequestListPage {
  items: PurchaseRequestSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export type CreatePurchaseRequestBody = RequestBodyFor<
  "/api/v1/procurement/purchase-requests",
  "post"
>;

export type UpdatePurchaseRequestBody = RequestBodyFor<
  "/api/v1/procurement/purchase-requests/{id}",
  "patch"
>;

export async function listPurchaseRequests(
  projectId: string,
  params?: {
    status?: string;
    priority?: string;
    fromDate?: string;
    toDate?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<PurchaseRequestListPage> {
  const res = await openapiRequest("/api/v1/procurement/purchase-requests", "get", {
    query: { projectId, ...params },
    signal,
  });
  return res.data as unknown as PurchaseRequestListPage;
}

export async function createPurchaseRequest(
  body: CreatePurchaseRequestBody,
): Promise<PurchaseRequestDetails> {
  const res = await openapiRequest("/api/v1/procurement/purchase-requests", "post", {
    body,
  });
  return res.data as unknown as PurchaseRequestDetails;
}

export async function getPurchaseRequest(
  id: string,
  signal?: AbortSignal,
): Promise<PurchaseRequestDetails> {
  const res = await openapiRequest("/api/v1/procurement/purchase-requests/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as PurchaseRequestDetails;
}

export async function submitPurchaseRequest(
  id: string,
): Promise<PurchaseRequestDetails> {
  const res = await openapiRequest(
    "/api/v1/procurement/purchase-requests/{id}/submit",
    "post",
    { pathParams: { id } },
  );
  return res.data as unknown as PurchaseRequestDetails;
}

export async function updatePurchaseRequest(
  id: string,
  body: UpdatePurchaseRequestBody,
): Promise<PurchaseRequestDetails> {
  const res = await openapiRequest(
    "/api/v1/procurement/purchase-requests/{id}",
    "patch",
    { pathParams: { id }, body },
  );
  return res.data as unknown as PurchaseRequestDetails;
}

export async function cancelPurchaseRequest(
  id: string,
  reason: string,
): Promise<PurchaseRequestDetails> {
  const res = await openapiRequest(
    "/api/v1/procurement/purchase-requests/{id}/cancel",
    "post",
    { pathParams: { id }, body: { reason } },
  );
  return res.data as unknown as PurchaseRequestDetails;
}
