import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";
import { buildUpstreamErrorResponse } from "@/lib/security/bff-responses";
import { setOperatorCookies, type OperatorSessionMeta } from "@/lib/security/operator-cookies";

type OperatorLoginRequest = components["schemas"]["OperatorLoginRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  let body: OperatorLoginRequest;
  try {
    body = (await req.json()) as OperatorLoginRequest;
  } catch {
    return NextResponse.json(
      { title: "Invalid request body", status: 400 },
      { status: 400 },
    );
  }

  const apiBase = getApiBaseUrl();
  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/operator/v1/auth/login`, {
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
      { title: "Operator authentication service unavailable", status: 503 },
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

  const accessToken = typeof data.accessToken === "string" ? data.accessToken : "";
  const expiresInSeconds =
    typeof data.expiresInSeconds === "number" ? data.expiresInSeconds : 900;
  const meta: OperatorSessionMeta = {
    operatorId: String(data.operatorId ?? ""),
    email: String(data.email ?? ""),
    roles: Array.isArray(data.roles) ? (data.roles as string[]) : [],
    permissions: Array.isArray(data.permissions) ? (data.permissions as string[]) : [],
    expiresAt: Date.now() + expiresInSeconds * 1000,
  };

  const response = NextResponse.json(meta, { status: 200 });
  if (accessToken) {
    setOperatorCookies(response, req, accessToken, meta, expiresInSeconds);
  }
  return response;
}
