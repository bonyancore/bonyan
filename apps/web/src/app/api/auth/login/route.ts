import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders, setRefreshCookie } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";
import { buildUpstreamErrorResponse } from "@/lib/security/bff-responses";

type LoginRequest = components["schemas"]["LoginRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  let body: LoginRequest;
  try {
    body = (await req.json()) as LoginRequest;
  } catch {
    return NextResponse.json(
      { title: "Invalid request body", status: 400 },
      { status: 400 },
    );
  }

  const apiBase = getApiBaseUrl();
  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/api/v1/platform/auth/login`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...buildForwardedHeaders(req),
      },
      body: JSON.stringify(body),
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
    return buildUpstreamErrorResponse(upstream, text, data);
  }

  const { refreshToken, ...safePayload } = data;
  const response = NextResponse.json(safePayload, { status: 200 });

  if (typeof refreshToken === "string" && refreshToken.length > 0) {
    setRefreshCookie(response, req, refreshToken);
  }

  return response;
}
