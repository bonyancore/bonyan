import { openapiRequest, type QueryParamsFor } from "@/lib/api/openapi";

export function listCostCodes(
  query?: QueryParamsFor<"/api/v1/core/cost-codes", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/cost-codes", "get", { query, signal });
}

export function listUnits(
  query?: QueryParamsFor<"/api/v1/core/units", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/units", "get", { query, signal });
}

export interface MaterialSummary {
  id: string;
  code: string;
  categoryId: string;
  nameAr: string;
  nameEn: string;
  baseUnitCode: string;
  defaultPurchaseUnitCode: string | null;
  status: string;
  validityDays: number;
  isStandard: boolean;
  rowVersion: number;
}

export interface PartyRoleSummary {
  id: string;
  role: string;
  qualificationStatus: string;
  qualifiedUntil: string | null;
}

export interface PartySummary {
  id: string;
  partyNo: string;
  nameAr: string | null;
  nameEn: string | null;
  partyKind: string;
  status: string;
  countryCode: string;
  city: string | null;
  governorate: string | null;
  ratingScore: number | null;
  roles: PartyRoleSummary[];
  rowVersion: number;
}

export function listMaterials(
  query?: QueryParamsFor<"/api/v1/core/materials", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/materials", "get", { query, signal });
}

export function approveMaterial(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/materials/{id}/approve", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function deactivateMaterial(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/materials/{id}/deactivate", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function reactivateMaterial(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/materials/{id}/reactivate", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function listParties(
  query?: QueryParamsFor<"/api/v1/core/parties", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/parties", "get", { query, signal });
}

export function createParty(body: {
  partyKind: string;
  countryCode: string;
  nameAr?: string | null;
  nameEn?: string | null;
  roles?: string[] | null;
}) {
  return openapiRequest("/api/v1/core/parties", "post", {
    body: {
      partyKind: body.partyKind,
      countryCode: body.countryCode,
      nameAr: body.nameAr ?? null,
      nameEn: body.nameEn ?? null,
      roles: body.roles ?? null,
    },
  });
}

export function approveParty(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/parties/{id}/approve", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function blockParty(
  id: string,
  body: { scope: string; reasonCode: string; reason?: string | null },
  ifMatch: string,
) {
  return openapiRequest("/api/v1/core/parties/{id}/block", "post", {
    pathParams: { id },
    body: { scope: body.scope, reasonCode: body.reasonCode, reason: body.reason ?? null },
    ifMatch,
  });
}

export function unblockParty(id: string, reason: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/parties/{id}/unblock", "post", {
    pathParams: { id },
    body: { reason },
    ifMatch,
  });
}

export function deactivateParty(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/parties/{id}/deactivate", "post", {
    pathParams: { id },
    ifMatch,
  });
}

export function reactivateParty(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/parties/{id}/reactivate", "post", {
    pathParams: { id },
    ifMatch,
  });
}
