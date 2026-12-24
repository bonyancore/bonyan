import { ApiError, type ProblemDetails } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";
import {
  broadcastLogout,
  runCoordinatedSessionRefresh,
} from "./session-coordinator";
import type {
  AuthTokenResponse,
  CurrentUser,
  LoginRequest,
  MePermissionsResponse,
} from "./types";

async function parseJsonResponse<T>(res: Response): Promise<T> {
  const text = await res.text();
  const data = text ? (JSON.parse(text) as unknown) : {};
  if (!res.ok) {
    throw new ApiError(res.status, data as ProblemDetails);
  }
  return data as T;
}

export function normalizeUserProfile(raw: Partial<CurrentUser> | null | undefined): CurrentUser {
  return {
    id: raw?.id ?? "",
    tenantId: raw?.tenantId ?? null,
    email: raw?.email ?? "",
    fullNameAr: raw?.fullNameAr ?? null,
    fullNameEn: raw?.fullNameEn ?? null,
    phone: raw?.phone ?? null,
    jobTitle: raw?.jobTitle ?? null,
    status: raw?.status ?? "active",
    locale: raw?.locale ?? "ar",
    numerals: raw?.numerals ?? "western",
    calendarPref: raw?.calendarPref ?? "gregorian",
    timeZone: raw?.timeZone ?? null,
    mfaEnabled: Boolean(raw?.mfaEnabled),
    lastLoginAt: raw?.lastLoginAt ?? null,
    roles: Array.isArray(raw?.roles) ? raw.roles : [],
    permissions: Array.isArray(raw?.permissions) ? raw.permissions : [],
  };
}

export interface AcceptInvitationInput {
  token: string;
  password: string;
  fullNameAr?: string | null;
  fullNameEn?: string | null;
  phone?: string | null;
}

export async function loginWithBff(input: LoginRequest): Promise<AuthTokenResponse> {
  const res = await fetch("/api/auth/login", {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify(input),
  });
  const payload = await parseJsonResponse<AuthTokenResponse>(res);
  return {
    ...payload,
    user: payload.user ? normalizeUserProfile(payload.user) : null,
  };
}

export async function acceptInvitationWithBff(
  input: AcceptInvitationInput,
): Promise<AuthTokenResponse> {
  const res = await fetch("/api/auth/invitations/accept", {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify(input),
  });
  const payload = await parseJsonResponse<AuthTokenResponse>(res);
  return {
    ...payload,
    user: payload.user ? normalizeUserProfile(payload.user) : null,
  };
}

export async function refreshSessionWithBff(): Promise<AuthTokenResponse | null> {
  return runCoordinatedSessionRefresh(async () => {
    let res: Response;
    try {
      res = await fetch("/api/auth/refresh", {
        method: "POST",
        headers: { Accept: "application/json" },
      });
    } catch {
      throw new ApiError(0, { title: "Network error", status: 0 });
    }
    if (res.status === 401 || res.status === 403) {
      return null;
    }
    if (!res.ok) {
      const retryHeader = res.headers.get("retry-after");
      const retryAfter = retryHeader ? Number(retryHeader) : undefined;
      let problem: ProblemDetails = { title: `Refresh failed with status ${res.status}`, status: res.status };
      try {
        const text = await res.text();
        if (text) {
          problem = JSON.parse(text) as ProblemDetails;
        }
      } catch {
        void 0;
      }
      throw new ApiError(
        res.status,
        problem,
        Number.isFinite(retryAfter) ? retryAfter : undefined,
      );
    }
    const payload = await parseJsonResponse<AuthTokenResponse>(res);
    return {
      ...payload,
      user: payload.user ? normalizeUserProfile(payload.user) : null,
    };
  });
}

export async function logoutWithBff(
  accessToken: string | null,
): Promise<{ revoked: boolean }> {
  try {
    const res = await fetch("/api/auth/logout", {
      method: "POST",
      headers: accessToken ? { Authorization: `Bearer ${accessToken}` } : undefined,
    });
    if (!res.ok) {
      return { revoked: false };
    }
    const data = (await res.json()) as { revoked?: boolean };
    return { revoked: Boolean(data.revoked) };
  } catch {
    return { revoked: false };
  } finally {
    broadcastLogout();
  }
}

export async function fetchCurrentUser(): Promise<CurrentUser> {
  const res = await openapiRequest("/api/v1/platform/auth/me", "get");
  const raw = res.data as Partial<CurrentUser> | undefined;
  return normalizeUserProfile(raw);
}

export async function fetchMyPermissions(
  projectId?: string | null,
): Promise<MePermissionsResponse> {
  const res = await openapiRequest("/api/v1/platform/me/permissions", "get", {
    query: projectId ? { projectId } : undefined,
  });
  const raw = res.data as Partial<MePermissionsResponse> | undefined;
  return {
    userId: raw?.userId ?? "",
    tenantId: raw?.tenantId ?? "",
    projectId: raw?.projectId ?? null,
    roles: Array.isArray(raw?.roles) ? raw.roles : [],
    permissions: Array.isArray(raw?.permissions) ? raw.permissions : [],
    hasProjectViewAll: Boolean(raw?.hasProjectViewAll),
    visibleProjectIds: Array.isArray(raw?.visibleProjectIds) ? raw.visibleProjectIds : [],
    projectScope: raw?.projectScope ?? null,
  };
}
