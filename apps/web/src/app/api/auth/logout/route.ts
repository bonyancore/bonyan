import { NextRequest, NextResponse } from "next/server";
import { getApiBaseUrl } from "@/lib/api/config";
import {
  buildForwardedHeaders,
  deleteRefreshCookie,
  readRefreshCookie,
} from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";

async function callUpstreamLogout(
  apiBase: string,
  authHeader: string,
  forwarded: Record<string, string>,
): Promise<Response | null> {
  try {
    return await fetch(`${apiBase}/api/v1/platform/auth/logout`, {
      method: "POST",
      headers: {
        Authorization: authHeader,
        Accept: "application/json",
        ...forwarded,
      },
    });
  } catch {
    return null;
  }
}

async function refreshAndLogout(
  apiBase: string,
  refreshToken: string,
  forwarded: Record<string, string>,
): Promise<boolean> {
  try {
    const refreshRes = await fetch(`${apiBase}/api/v1/platform/auth/refresh`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...forwarded,
      },
      body: JSON.stringify({ refreshToken }),
    });
    if (!refreshRes.ok) {
      return false;
    }
    const data = (await refreshRes.json()) as { accessToken?: string };
    if (!data.accessToken) {
      return false;
    }
    const logoutRes = await callUpstreamLogout(
      apiBase,
      `Bearer ${data.accessToken}`,
      forwarded,
    );
    return Boolean(logoutRes && logoutRes.ok);
  } catch {
    return false;
  }
}

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  const authHeader = req.headers.get("authorization");
  const refreshToken = readRefreshCookie(req);
  const apiBase = getApiBaseUrl();
  const forwarded = buildForwardedHeaders(req);

  let revoked = false;

  if (authHeader) {
    const logoutRes = await callUpstreamLogout(apiBase, authHeader, forwarded);
    if (logoutRes && logoutRes.ok) {
      revoked = true;
    } else if ((!logoutRes || logoutRes.status === 401) && refreshToken) {
      revoked = await refreshAndLogout(apiBase, refreshToken, forwarded);
    }
  } else if (refreshToken) {
    revoked = await refreshAndLogout(apiBase, refreshToken, forwarded);
  }

  const response = NextResponse.json({ ok: true, revoked }, { status: 200 });
  deleteRefreshCookie(response, req);
  return response;
}
