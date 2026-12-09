import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { assertSameOrigin } from "@/lib/security/bff-origin";

type RefreshTokenRequest = components["schemas"]["RefreshTokenRequest"];

const REFRESH_COOKIE = "bonyan_refresh_token";

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;
  const refreshToken = req.cookies.get(REFRESH_COOKIE)?.value;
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
      headers: { "Content-Type": "application/json", Accept: "application/json" },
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
    const res = NextResponse.json(data, { status: upstream.status });
    if (upstream.status === 401 || upstream.status === 403) {
      res.cookies.delete(REFRESH_COOKIE);
    }
    return res;
  }

  const { refreshToken: nextRefreshToken, ...safePayload } = data;
  const response = NextResponse.json(safePayload, { status: 200 });

  if (typeof nextRefreshToken === "string" && nextRefreshToken.length > 0) {
    response.cookies.set(REFRESH_COOKIE, nextRefreshToken, {
      httpOnly: true,
      secure: req.nextUrl.protocol === "https:",
      sameSite: "lax",
      path: "/",
      maxAge: 60 * 60 * 24 * 30,
    });
  }

  return response;
}
