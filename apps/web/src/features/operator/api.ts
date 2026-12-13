import type { components } from "@contracts/openapi/v1";
import { ApiError, type ProblemDetails } from "@/lib/api/client";
import type {
  EffectiveEntitlementStatus,
  EntitlementSource,
  EntitlementStatus,
  ModuleEntitlementDto,
  ModuleKind,
  SectionCatalogDto,
} from "@/features/entitlements";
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

export interface CreateTenantResponse {
  tenantId: string;
  code: string;
  status: string;
  planCode: string;
  adminUserId: string;
  adminEmail: string;
  entitlementsVersion: number;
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

const MODULE_KIND_MAP: Record<number, ModuleKind> = {
  0: "Foundation",
  1: "Module",
  2: "Addon",
};
const ENTITLEMENT_STATUS_MAP: Record<number, EntitlementStatus> = {
  0: "Trial",
  1: "Active",
  2: "ReadOnly",
  3: "Suspended",
};
const EFFECTIVE_ENTITLEMENT_STATUS_MAP: Record<number, EffectiveEntitlementStatus> = {
  0: "NotEnabled",
  1: "Trial",
  2: "Active",
  3: "ReadOnly",
  4: "Suspended",
};
const ENTITLEMENT_SOURCE_MAP: Record<number, EntitlementSource> = {
  0: "Plan",
  1: "Addon",
  2: "Trial",
  3: "Promo",
  4: "Manual",
};

function asNumber(value: unknown): number | null {
  if (typeof value === "number") return value;
  if (typeof value === "string" && value.trim() !== "" && !Number.isNaN(Number(value))) {
    return Number(value);
  }
  return null;
}

function normalizeModuleKind(value: unknown): ModuleKind {
  if (typeof value === "string") return value as ModuleKind;
  const n = asNumber(value);
  if (n !== null && MODULE_KIND_MAP[n]) return MODULE_KIND_MAP[n];
  return "Module";
}

function normalizeEntitlementStatus(value: unknown): EntitlementStatus | null {
  if (value == null) return null;
  if (typeof value === "string") return value as EntitlementStatus;
  const n = asNumber(value);
  if (n !== null && ENTITLEMENT_STATUS_MAP[n]) return ENTITLEMENT_STATUS_MAP[n];
  return null;
}

function normalizeEffectiveEntitlementStatus(value: unknown): EffectiveEntitlementStatus {
  if (typeof value === "string") return value as EffectiveEntitlementStatus;
  const n = asNumber(value);
  if (n !== null && EFFECTIVE_ENTITLEMENT_STATUS_MAP[n]) return EFFECTIVE_ENTITLEMENT_STATUS_MAP[n];
  return "NotEnabled";
}

function normalizeEntitlementSource(value: unknown): EntitlementSource | null {
  if (value == null) return null;
  if (typeof value === "string") return value as EntitlementSource;
  const n = asNumber(value);
  if (n !== null && ENTITLEMENT_SOURCE_MAP[n]) return ENTITLEMENT_SOURCE_MAP[n];
  return null;
}

function normalizeModuleEntitlement(raw: ModuleEntitlementDto): ModuleEntitlementDto {
  const r = raw as unknown as Record<string, unknown>;
  return {
    ...raw,
    kind: normalizeModuleKind(r.kind),
    storedStatus: normalizeEntitlementStatus(r.storedStatus),
    effectiveStatus: normalizeEffectiveEntitlementStatus(r.effectiveStatus),
    source: normalizeEntitlementSource(r.source),
  };
}

export async function getTenantDetail(
  id: string,
  signal?: AbortSignal,
): Promise<TenantDetailDto> {
  const raw = await bffRequest<TenantDetailDto>(`/api/operator/proxy/tenants/${encodeURIComponent(id)}`, {
    signal,
  });
  return {
    ...raw,
    entitlements: (raw.entitlements ?? []).map(normalizeModuleEntitlement),
  };
}

export function createTenant(
  body: CreateTenantRequest,
  idempotencyKey: string,
): Promise<CreateTenantResponse> {
  return bffRequest<CreateTenantResponse>("/api/operator/proxy/tenants", {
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

export async function listCatalog(signal?: AbortSignal): Promise<OperatorCatalogDto> {
  const raw = await bffRequest<OperatorCatalogDto>("/api/operator/proxy/catalog", { signal });
  return {
    ...raw,
    modules: (raw.modules ?? []).map((mod) => {
      const r = mod as unknown as Record<string, unknown>;
      return {
        ...mod,
        kind: normalizeModuleKind(r.kind),
      };
    }),
  };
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
