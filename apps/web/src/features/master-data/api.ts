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

export function listMaterials(
  query?: QueryParamsFor<"/api/v1/core/materials", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/materials", "get", { query, signal });
}

export function listParties(
  query?: QueryParamsFor<"/api/v1/core/parties", "get">,
  signal?: AbortSignal,
) {
  return openapiRequest("/api/v1/core/parties", "get", { query, signal });
}
