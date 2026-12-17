import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

/**
 * Procurement — Purchase Requests.
 *
 * The Procurement endpoints do not publish response schemas in OpenAPI, so the
 * response shapes below are transcribed from
 * `Procurement.Contracts/Dtos/PurchaseRequests.cs`. Request bodies stay typed
 * off the generated contract.
 *
 * The backend currently exposes create, read-by-id and submit only. There is no
 * list endpoint, so there is no purchase-request register in the UI.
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
}

export interface PurchaseRequestDetails {
  id: string;
  prNumber: string | null;
  projectId: string;
  status: string;
  requestedBy: string | null;
  priority: string | null;
  notes: string | null;
  currency: string | null;
  estimatedAmount: number | null;
  approvalInstanceId: string | null;
  budgetStatus: string | null;
  rejectionReason: string | null;
  rowVersion: number;
  lines: PurchaseRequestLineDetails[];
}

export type CreatePurchaseRequestBody = RequestBodyFor<
  "/api/v1/procurement/purchase-requests",
  "post"
>;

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
