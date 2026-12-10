import type { components } from "@contracts/openapi/v1";
import { ApiError, type ProblemDetails } from "@/lib/api/client";
import type { ModuleEntitlementDto, SectionCatalogDto } from "@/features/entitlements";
import type { OperatorSessionMeta } from "@/lib/security/operator-cookies";

export type OperatorLoginRequest = components["schemas"]["OperatorLoginRequest"];
export type OperatorMfaEnrollRequest = components["schemas"]["OperatorMfaEnrollRequest"];
export type OperatorMfaActivateRequest = components["schemas"]["OperatorMfaActivateRequest"];
export type CreateTenantRequest = components["schemas"]["CreateTenantRequest"];
export interface RetryProvisioningRequest {
  adminEmail?: string | null;
  adminFullNameAr?: string | null;
  adminFullNameEn?: string | null;
}

export interface ModuleCatalogDto {
  code: string;
  sectionCode: string;
  nameAr: string;
  nameEn: string;
  kind: string;
  dependsOn: string[];
  features: string[];
  release: string;
  isSellable: boolean;
}
export type GrantTenantEntitlementRequest = components["schemas"]["GrantTenantEntitlementRequest"];
export type ChangeModuleSubPlanRequest = components["schemas"]["ChangeModuleSubPlanRequest"];
export type ChangeTenantPlanRequest = components["schemas"]["ChangeTenantPlanRequest"];
export type ConfirmPlanDowngradeRequest = components["schemas"]["ConfirmPlanDowngradeRequest"];
export type CreatePlanRequest = components["schemas"]["CreatePlanRequest"];
export type UpdatePlanRequest = components["schemas"]["UpdatePlanRequest"];

export interface OperatorMfaEnrollResponse {
  operatorId: string;
  email: string;
  secretBase32: string;
  otpAuthUri: string;
}

export interface TenantSummaryDto {
  id: string;
  code: string;
  nameAr: string | null;
  nameEn: string | null;
  status: string;
  planCode: string;
  entitlementsVersion: number;
}

export interface TenantDetailDto extends TenantSummaryDto {
  baseCurrency: string;
  timeZone: string;
  defaultLocale: string;
  countryCode: string;
  permissionsVersion: number;
  entitlements: ModuleEntitlementDto[];
}

export interface PlanModuleDefaultDto {
  moduleCode: string;
  included: boolean;
  limits: Record<string, number>;
}

export interface PlanDto {
  code: string;
  nameAr: string;
  nameEn: string;
  tierRank: number;
  isAvailableForNewSubscriptions: boolean;
  modules: PlanModuleDefaultDto[];
}

export interface OperatorCatalogDto {
  sections: SectionCatalogDto[];
  modules: ModuleCatalogDto[];
}

export interface UsageViolationDto {
  metric: string;
  currentUsage: number;
  targetLimit: number;
}

export interface ChangeTenantPlanResponse {
  tenantId: string;
  currentPlanCode: string;
  targetPlanCode: string;
  applied: boolean;
  status: "Applied" | "PendingConfirmation" | "UsageVerificationUnavailable" | "ExceedsUsage";
  reviewId?: string | null;
  expiresAt?: string | null;
  violations?: UsageViolationDto[] | null;
  entitlementsVersion?: number | null;
}

function parseRetryAfter(header: string | null): number | undefined {
  if (!header) return undefined;
  const n = Number(header);
  return Number.isFinite(n) && n >= 0 ? Math.ceil(n) : undefined;
}

async function bffRequest<T>(
  url: string,
  options: {
    method?: string;
    body?: unknown;
    idempotencyKey?: string;
    signal?: AbortSignal;
  } = {},
): Promise<T> {
  const headers: Record<string, string> = {
    Accept: "application/json",
  };
  if (options.body !== undefined) {
    headers["Content-Type"] = "application/json";
  }
  if (options.idempotencyKey) {
    headers["Idempotency-Key"] = options.idempotencyKey;
  }

  const res = await fetch(url, {
    method: options.method ?? "GET",
    headers,
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    signal: options.signal,
  });

  if (!res.ok) {
    const text = await res.text();
    let problem: ProblemDetails = { status: res.status, title: res.statusText };
    if (text) {
      try {
        problem = JSON.parse(text) as ProblemDetails;
      } catch {
        problem = { status: res.status, detail: text };
      }
    }
    throw new ApiError(res.status, problem, parseRetryAfter(res.headers.get("Retry-After")));
  }

  if (res.status === 204) {
    return undefined as T;
  }
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export function fetchOperatorSession(signal?: AbortSignal): Promise<OperatorSessionMeta> {
  return bffRequest<OperatorSessionMeta>("/api/operator/session", { signal });
}

export function loginOperator(body: OperatorLoginRequest): Promise<OperatorSessionMeta> {
  return bffRequest<OperatorSessionMeta>("/api/operator/login", {
    method: "POST",
    body,
  });
}

export function logoutOperator(): Promise<{ ok: boolean }> {
  return bffRequest<{ ok: boolean }>("/api/operator/logout", {
    method: "POST",
  });
}

export function enrollOperatorMfa(
  body: OperatorMfaEnrollRequest,
): Promise<OperatorMfaEnrollResponse> {
  return bffRequest<OperatorMfaEnrollResponse>("/api/operator/mfa/enroll", {
    method: "POST",
    body,
  });
}

export function activateOperatorMfa(body: OperatorMfaActivateRequest): Promise<void> {
  return bffRequest<void>("/api/operator/mfa/activate", {
    method: "POST",
    body,
  });
}

export async function listTenants(signal?: AbortSignal): Promise<TenantSummaryDto[]> {
  const raw = await bffRequest<TenantSummaryDto[] | { items?: TenantSummaryDto[] }>(
    "/api/operator/proxy/tenants",
    { signal },
  );
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export function getTenantDetail(
  id: string,
  signal?: AbortSignal,
): Promise<TenantDetailDto> {
  return bffRequest<TenantDetailDto>(`/api/operator/proxy/tenants/${encodeURIComponent(id)}`, {
    signal,
  });
}

export function createTenant(
  body: CreateTenantRequest,
  idempotencyKey: string,
): Promise<TenantSummaryDto> {
  return bffRequest<TenantSummaryDto>("/api/operator/proxy/tenants", {
    method: "POST",
    body,
    idempotencyKey,
  });
}

export function retryTenantProvisioning(
  id: string,
  body: RetryProvisioningRequest,
  idempotencyKey: string,
): Promise<TenantDetailDto> {
  return bffRequest<TenantDetailDto>(
    `/api/operator/proxy/tenants/${encodeURIComponent(id)}/retry-provisioning`,
    { method: "POST", body, idempotencyKey },
  );
}

export function grantTenantEntitlement(
  id: string,
  body: GrantTenantEntitlementRequest,
  idempotencyKey: string,
): Promise<TenantDetailDto> {
  return bffRequest<TenantDetailDto>(
    `/api/operator/proxy/tenants/${encodeURIComponent(id)}/entitlements`,
    { method: "POST", body, idempotencyKey },
  );
}

export function changeModulePlan(
  id: string,
  moduleCode: string,
  body: ChangeModuleSubPlanRequest,
  idempotencyKey: string,
): Promise<TenantDetailDto> {
  return bffRequest<TenantDetailDto>(
    `/api/operator/proxy/tenants/${encodeURIComponent(id)}/entitlements/${encodeURIComponent(moduleCode)}/change-plan`,
    { method: "POST", body, idempotencyKey },
  );
}

export function changeTenantPlan(
  id: string,
  body: ChangeTenantPlanRequest,
  idempotencyKey: string,
): Promise<ChangeTenantPlanResponse> {
  return bffRequest<ChangeTenantPlanResponse>(
    `/api/operator/proxy/tenants/${encodeURIComponent(id)}/plan`,
    { method: "POST", body, idempotencyKey },
  );
}

export function confirmPlanDowngrade(
  id: string,
  body: ConfirmPlanDowngradeRequest,
  idempotencyKey: string,
): Promise<ChangeTenantPlanResponse> {
  return bffRequest<ChangeTenantPlanResponse>(
    `/api/operator/proxy/tenants/${encodeURIComponent(id)}/plan/confirm-downgrade`,
    { method: "POST", body, idempotencyKey },
  );
}

export function listCatalog(signal?: AbortSignal): Promise<OperatorCatalogDto> {
  return bffRequest<OperatorCatalogDto>("/api/operator/proxy/catalog", { signal });
}

export async function listPlans(signal?: AbortSignal): Promise<PlanDto[]> {
  const raw = await bffRequest<PlanDto[] | { items?: PlanDto[] }>(
    "/api/operator/proxy/plans",
    { signal },
  );
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export function createPlan(
  body: CreatePlanRequest,
  idempotencyKey: string,
): Promise<PlanDto> {
  return bffRequest<PlanDto>("/api/operator/proxy/plans", {
    method: "POST",
    body,
    idempotencyKey,
  });
}

export function updatePlan(
  code: string,
  body: UpdatePlanRequest,
  idempotencyKey: string,
): Promise<PlanDto> {
  return bffRequest<PlanDto>(
    `/api/operator/proxy/plans/${encodeURIComponent(code)}`,
    { method: "PATCH", body, idempotencyKey },
  );
}
