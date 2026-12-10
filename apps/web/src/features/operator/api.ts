import type { components } from "@contracts/openapi/v1";
import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

export type OperatorLoginRequest = components["schemas"]["OperatorLoginRequest"];
export type OperatorMfaEnrollRequest = components["schemas"]["OperatorMfaEnrollRequest"];
export type OperatorMfaActivateRequest = components["schemas"]["OperatorMfaActivateRequest"];
export type ProvisionTenantRequest = RequestBodyFor<"/operator/v1/tenants", "post">;

export interface OperatorTenantSummary {
  id: string;
  code?: string;
  nameAr?: string | null;
  nameEn?: string | null;
  status?: string;
  planCode?: string | null;
}

export interface OperatorPlanSummary {
  code: string;
  name?: string;
  isActive?: boolean;
}

export async function operatorLogin(
  body: OperatorLoginRequest,
): Promise<{ accessToken?: string }> {
  const res = await openapiRequest("/operator/v1/auth/login", "post", {
    body,
    skipAuth: true,
  });
  return (res.data as unknown as { accessToken?: string }) ?? {};
}

export async function operatorMfaEnroll(
  body: OperatorMfaEnrollRequest,
): Promise<{ secretBase32?: string; otpAuthUri?: string }> {
  const res = await openapiRequest("/operator/v1/auth/mfa/enroll", "post", {
    body,
    skipAuth: true,
  });
  return (res.data as unknown as { secretBase32?: string; otpAuthUri?: string }) ?? {};
}

export async function operatorMfaActivate(
  body: OperatorMfaActivateRequest,
): Promise<void> {
  await openapiRequest("/operator/v1/auth/mfa/activate", "post", {
    body,
    skipAuth: true,
  });
}

export async function fetchOperatorTenants(
  operatorToken: string,
): Promise<OperatorTenantSummary[]> {
  const res = await openapiRequest("/operator/v1/tenants", "get", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
  });
  const raw = res.data as unknown as
    | OperatorTenantSummary[]
    | { items?: OperatorTenantSummary[] }
    | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function createOperatorTenant(
  operatorToken: string,
  body: ProvisionTenantRequest,
): Promise<OperatorTenantSummary> {
  const res = await openapiRequest("/operator/v1/tenants", "post", {
    skipAuth: true,
    headers: {
      Authorization: `Bearer ${operatorToken}`,
      "Idempotency-Key": crypto.randomUUID(),
    },
    body,
  });
  return (res.data as unknown as OperatorTenantSummary) ?? { id: "" };
}

export async function retryTenantProvisioning(
  operatorToken: string,
  id: string,
): Promise<void> {
  await openapiRequest("/operator/v1/tenants/{id}/retry-provisioning", "post", {
    skipAuth: true,
    headers: {
      Authorization: `Bearer ${operatorToken}`,
      "Idempotency-Key": crypto.randomUUID(),
    },
    pathParams: { id },
  });
}

export async function fetchOperatorPlans(
  operatorToken: string,
): Promise<OperatorPlanSummary[]> {
  const res = await openapiRequest("/operator/v1/plans", "get", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
  });
  const raw = res.data as unknown as
    | OperatorPlanSummary[]
    | { items?: OperatorPlanSummary[] }
    | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function fetchOperatorTenantDetail(
  operatorToken: string,
  id: string,
): Promise<OperatorTenantSummary & Record<string, unknown>> {
  const res = await openapiRequest("/operator/v1/tenants/{id}", "get", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    pathParams: { id },
  });
  return (res.data as unknown as OperatorTenantSummary & Record<string, unknown>) ?? { id };
}

export async function grantTenantEntitlement(
  operatorToken: string,
  id: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/operator/v1/tenants/{id}/entitlements", "post", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    pathParams: { id },
    body: body as never,
  });
}

export async function changeEntitlementPlan(
  operatorToken: string,
  id: string,
  moduleCode: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest(
    "/operator/v1/tenants/{id}/entitlements/{moduleCode}/change-plan",
    "post",
    {
      skipAuth: true,
      headers: { Authorization: `Bearer ${operatorToken}` },
      pathParams: { id, moduleCode },
      body: body as never,
    },
  );
}

export async function changeTenantPlan(
  operatorToken: string,
  id: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/operator/v1/tenants/{id}/plan", "post", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    pathParams: { id },
    body: body as never,
  });
}

export async function confirmTenantDowngrade(
  operatorToken: string,
  id: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/operator/v1/tenants/{id}/plan/confirm-downgrade", "post", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    pathParams: { id },
    body: body as never,
  });
}

export async function fetchOperatorCatalog(
  operatorToken: string,
): Promise<unknown[]> {
  const res = await openapiRequest("/operator/v1/catalog", "get", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
  });
  const raw = res.data as unknown as unknown[] | { items?: unknown[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function createOperatorPlan(
  operatorToken: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/operator/v1/plans", "post", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    body: body as never,
  });
}

export async function updateOperatorPlan(
  operatorToken: string,
  code: string,
  body: Record<string, unknown>,
): Promise<void> {
  await openapiRequest("/operator/v1/plans/{code}", "patch", {
    skipAuth: true,
    headers: { Authorization: `Bearer ${operatorToken}` },
    pathParams: { code },
    body: body as never,
  });
}
