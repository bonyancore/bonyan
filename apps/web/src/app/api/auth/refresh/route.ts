import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import {
  buildForwardedHeaders,
  deleteRefreshCookie,
  readRefreshCookie,
  setRefreshCookie,
} from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";
import { buildUpstreamErrorResponse } from "@/lib/security/bff-responses";

type RefreshTokenRequest = components["schemas"]["RefreshTokenRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  const refreshToken = readRefreshCookie(req);
  if (!refreshToken) {
    return NextResponse.json(
      { title: "No refresh session", status: 401 },
      { status: 401 },
    );
  }

  const apiBase = getApiBaseUrl();
  const payload: RefreshTokenRequest = { refreshToken };

  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/api/v1/platform/auth/refresh`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...buildForwardedHeaders(req),
      },
      body: JSON.stringify(payload),
    });
  } catch {
    return NextResponse.json(
      { title: "Authentication service unavailable", status: 503 },
      { status: 503 },
    );
  }

  const text = await upstream.text();
  let data: Record<string, unknown> = {};
  if (text) {
    try {
      data = JSON.parse(text) as Record<string, unknown>;
    } catch {
      data = { detail: text };
    }
  }

  if (!upstream.ok) {
    const res = buildUpstreamErrorResponse(upstream, text, data);
    if (upstream.status === 401 || upstream.status === 403) {
      deleteRefreshCookie(res, req);
    }
    return res;
  }

  const { refreshToken: nextRefreshToken, ...safePayload } = data;
  const response = NextResponse.json(safePayload, { status: 200 });

  if (typeof nextRefreshToken === "string" && nextRefreshToken.length > 0) {
    setRefreshCookie(response, req, nextRefreshToken);
  }

  return response;
}
