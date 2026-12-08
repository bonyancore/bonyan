import { ApiError, type ProblemDetails } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";
import type { AuthTokenResponse, CurrentUser, LoginRequest } from "./types";

async function parseJsonResponse<T>(res: Response): Promise<T> {
  const text = await res.text();
  const data = text ? (JSON.parse(text) as unknown) : {};
  if (!res.ok) {
    throw new ApiError(res.status, data as ProblemDetails);
  }
  return data as T;
}

export async function loginWithBff(input: LoginRequest): Promise<AuthTokenResponse> {
  const res = await fetch("/api/auth/login", {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify(input),
  });
  return parseJsonResponse<AuthTokenResponse>(res);
}

let inFlightBffRefresh: Promise<AuthTokenResponse | null> | null = null;

export async function refreshSessionWithBff(): Promise<AuthTokenResponse | null> {
  if (!inFlightBffRefresh) {
    inFlightBffRefresh = (async () => {
      const res = await fetch("/api/auth/refresh", {
        method: "POST",
        headers: { Accept: "application/json" },
      });
      if (!res.ok) {
        return null;
      }
      return parseJsonResponse<AuthTokenResponse>(res);
    })().finally(() => {
      inFlightBffRefresh = null;
    });
  }
  return inFlightBffRefresh;
}

export async function logoutWithBff(accessToken: string | null): Promise<void> {
  await fetch("/api/auth/logout", {
    method: "POST",
    headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : undefined,
  });
}

export async function fetchCurrentUser(): Promise<CurrentUser> {
  const res = await openapiRequest("/api/v1/platform/auth/me", "get");
  const raw = res.data as unknown as Partial<CurrentUser> | undefined;
  return {
    id: raw?.id ?? "",
    email: raw?.email ?? "",
    name: raw?.name ?? null,
    nameAr: raw?.nameAr ?? null,
    tenantId: raw?.tenantId ?? null,
    tenantName: raw?.tenantName ?? null,
    roles: Array.isArray(raw?.roles) ? raw.roles : [],
    permissions: Array.isArray(raw?.permissions) ? raw.permissions : [],
  };
}
