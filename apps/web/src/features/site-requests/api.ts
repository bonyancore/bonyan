import type { ApiResponse } from "@/lib/api/client";
import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

/**
 * Planning Site Requests — the entry point of the Money Loop
 * (Site Request → Purchase Order → Delivery → Certificate → Retention → Cash Forecast).
 *
 * The Planning endpoints do not publish response schemas in OpenAPI, so the response
 * shapes below are transcribed from `Planning.Contracts/Dtos/SiteRequests.cs`.
 * Request bodies stay typed off the generated contract.
 */

export interface SiteRequestLine {
  id: string;
  lineNo: number;
  costCodeId: string;
  materialId: string | null;
  itemDescription: string | null;
  quantity: number;
  unitCode: string;
  neededByDate: string;
  /** Omitted by the backend when the caller is not authorized to see pricing. */
  estimatedUnitPrice?: number | null;
}

export interface SiteRequest {
  id: string;
  requestNo: string;
  projectId: string;
  workPackageId: string;
  activityId: string | null;
  zoneId: string | null;
  clientRequestId: string;
  requestedBy: string;
  confirmedBy: string | null;
  neededByDate: string;
  requestType: string;
  priority: string;
  currency: string;
  status: string;
  decisionNote: string | null;
  notes: string | null;
  lines: SiteRequestLine[];
  rowVersion: number;
  /** Purchase request created from this site request, if conversion has occurred. */
  purchaseRequestId?: string | null;
}

export type CreateSiteRequestBody = RequestBodyFor<"/api/v1/planning/site-requests", "post">;
export type ConfirmSiteRequestBody = RequestBodyFor<
  "/api/v1/planning/site-requests/{id}/confirm",
  "post"
>;
export type SiteRequestDecisionBody = RequestBodyFor<
  "/api/v1/planning/site-requests/{id}/reject",
  "post"
>;

/** Mirrors the domain rules in `SiteRequest.Create`. */
export const REQUEST_TYPES = ["material", "equipment", "labour"] as const;
export const REQUEST_PRIORITIES = ["normal", "urgent"] as const;

export type RequestType = (typeof REQUEST_TYPES)[number];
export type RequestPriority = (typeof REQUEST_PRIORITIES)[number];

/** Statuses reachable through the API, in lifecycle order. */
export const SITE_REQUEST_STATUSES = [
  "draft",
  "submitted",
  "confirmed",
  "returned",
  "rejected",
  "cancelled",
] as const;

export type SiteRequestStatus = (typeof SITE_REQUEST_STATUSES)[number];

export function listSiteRequests(
  projectId: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequest[]>> {
  return openapiRequest("/api/v1/planning/site-requests", "get", {
    query: { projectId },
    signal,
  }) as unknown as Promise<ApiResponse<SiteRequest[]>>;
}

/** Requests awaiting a confirm/reject/return decision. Requires `planning.site_request.confirm`. */
export function listSiteRequestQueue(
  projectId: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequest[]>> {
  return openapiRequest("/api/v1/planning/site-requests/queue", "get", {
    query: { projectId },
    signal,
  }) as unknown as Promise<ApiResponse<SiteRequest[]>>;
}

export function getSiteRequest(
  id: string,
  signal?: AbortSignal,
): Promise<ApiResponse<SiteRequest>> {
  return openapiRequest("/api/v1/planning/site-requests/{id}", "get", {
    pathParams: { id },
    signal,
  }) as unknown as Promise<ApiResponse<SiteRequest>>;
}

/**
 * Creates a draft. `clientRequestId` is the caller-supplied idempotency identity for the
 * request itself; the transport additionally sends an Idempotency-Key header, which the
 * endpoint requires.
 */
export function createSiteRequest(body: CreateSiteRequestBody) {
  return openapiRequest("/api/v1/planning/site-requests", "post", {
    body,
    idempotent: true,
  });
}

export function submitSiteRequest(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/submit", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function confirmSiteRequest(id: string, body: ConfirmSiteRequestBody, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/confirm", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function rejectSiteRequest(id: string, body: SiteRequestDecisionBody, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/reject", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function returnSiteRequest(id: string, body: SiteRequestDecisionBody, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/return", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function cancelSiteRequest(id: string, body: SiteRequestDecisionBody, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/cancel", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function completeSiteRequest(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/planning/site-requests/{id}/complete", "post", {
    pathParams: { id },
    ifMatch,
  });
}
