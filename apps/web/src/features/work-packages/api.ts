import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type QueryParamsFor,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface WorkPackageItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  tradeId: string;
  status: string;
  projectId: string;
  progressMethod?: string;
  isTimeRelated?: boolean;
  rowVersion: number;
}

export interface TradeItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string | null;
  isEnabled?: boolean;
}

export interface TradeTemplateItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  projectType?: string | null;
  descriptionAr?: string | null;
  descriptionEn?: string | null;
  isSystem?: boolean;
  isActive?: boolean;
}

export interface TradeTemplateItemDetail {
  id: string;
  tradeId: string;
  tradeCode: string;
  tradeNameAr: string;
  tradeNameEn: string;
  scope: string;
  includeByDefault: boolean;
  isOptionalTrade: boolean;
  progressMethodOverride?: string | null;
  costCodeMode: string;
  sortOrder: number;
}

export interface TradeTemplateDetail {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  projectType?: string | null;
  descriptionAr?: string | null;
  descriptionEn?: string | null;
  isSystem?: boolean;
  isActive?: boolean;
  items: TradeTemplateItemDetail[];
}

export interface WorkPackagePage {
  items: WorkPackageItem[];
  nextCursor?: string | null;
}

export type ListWorkPackagesParams = QueryParamsFor<"/api/v1/core/work-packages", "get">;
export type CreateWorkPackageBody = RequestBodyFor<"/api/v1/core/work-packages", "post">;
export type UpdateWorkPackageBody = RequestBodyFor<"/api/v1/core/work-packages/{id}", "patch">;
export type SetCostCodesBody = RequestBodyFor<"/api/v1/core/work-packages/{id}/cost-codes", "put">;
export type ApplyTemplateBody = RequestBodyFor<"/api/v1/core/projects/{id}/apply-template", "post">;

export function listWorkPackages(
  query?: ListWorkPackagesParams,
  signal?: AbortSignal,
): Promise<ApiResponse<WorkPackagePage>> {
  return openapiRequest("/api/v1/core/work-packages", "get", {
    query,
    signal,
  }) as unknown as Promise<ApiResponse<WorkPackagePage>>;
}

export async function listAllWorkPackages(
  query?: ListWorkPackagesParams,
  signal?: AbortSignal,
): Promise<WorkPackageItem[]> {
  const items: WorkPackageItem[] = [];
  const seenCursors = new Set<string>();
  let cursor: string | null = null;

  do {
    const response = await listWorkPackages(cursor ? { ...query, cursor } : query, signal);
    items.push(...response.data.items);
    cursor = response.data.nextCursor ?? null;
    if (cursor && seenCursors.has(cursor)) {
      break;
    }
    if (cursor) {
      seenCursors.add(cursor);
    }
  } while (cursor);

  return items;
}

export function getWorkPackage(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/work-packages/{id}", "get", {
    pathParams: { id },
    signal,
  });
}

export function createWorkPackage(body: CreateWorkPackageBody) {
  return openapiRequest("/api/v1/core/work-packages", "post", { body });
}

export type BulkCreateWorkPackagesBody = RequestBodyFor<"/api/v1/core/work-packages:bulk", "post">;

export function bulkCreateWorkPackages(body: BulkCreateWorkPackagesBody) {
  return openapiRequest("/api/v1/core/work-packages:bulk", "post", { body });
}

export function updateWorkPackage(id: string, body: UpdateWorkPackageBody, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function listTrades(signal?: AbortSignal): Promise<ApiResponse<TradeItem[]>> {
  return openapiRequest("/api/v1/core/trades", "get", { signal }) as unknown as Promise<
    ApiResponse<TradeItem[]>
  >;
}

export function listTradeTemplates(projectType?: string, signal?: AbortSignal): Promise<ApiResponse<TradeTemplateItem[]>> {
  return openapiRequest("/api/v1/core/trade-templates", "get", {
    query: projectType ? { projectType } : undefined,
    signal,
  }) as unknown as Promise<ApiResponse<TradeTemplateItem[]>>;
}

export function getTradeTemplate(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/trade-templates/{id}", "get", {
    pathParams: { id },
    signal,
  });
}

export function applyTemplate(projectId: string, body: ApplyTemplateBody) {
  return openapiRequest("/api/v1/core/projects/{id}/apply-template", "post", {
    pathParams: { id: projectId },
    body,
  });
}

export function setWorkPackageCostCodes(id: string, body: SetCostCodesBody) {
  return openapiRequest("/api/v1/core/work-packages/{id}/cost-codes", "put", {
    pathParams: { id },
    body,
  });
}

export function validateWorkPackageCostCode(projectId: string, workPackageId: string, costCodeId: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/work-packages/validate", "get", {
    query: { projectId, workPackageId, costCodeId } as never,
    signal,
  });
}

export function activateWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/activate", "post", { pathParams: { id }, ifMatch });
}
export function holdWorkPackage(id: string, body: { reason?: string }, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/hold", "post", { pathParams: { id }, body, ifMatch });
}
export function resumeWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/resume", "post", { pathParams: { id }, ifMatch });
}
export function completeWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/complete", "post", { pathParams: { id }, ifMatch });
}
export function reopenWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/reopen", "post", { pathParams: { id }, ifMatch });
}
export function archiveWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/archive", "post", { pathParams: { id }, ifMatch });
}
export function unarchiveWorkPackage(id: string, ifMatch: string) {
  return openapiRequest("/api/v1/core/work-packages/{id}/unarchive", "post", { pathParams: { id }, ifMatch });
}