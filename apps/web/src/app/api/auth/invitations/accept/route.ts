import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders, setRefreshCookie } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";

type AcceptInvitationRequest = components["schemas"]["AcceptInvitationRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  let body: AcceptInvitationRequest;
  try {
    body = (await req.json()) as AcceptInvitationRequest;
  } catch {
    return NextResponse.json(
      { title: "Invalid request body", status: 400 },
      { status: 400 },
    );
  }

  const apiBase = getApiBaseUrl();
  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/api/v1/platform/invitations/accept`, {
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
    return NextResponse.json(data, { status: upstream.status });
  }

  const { refreshToken, ...safePayload } = data;
  const response = NextResponse.json(safePayload, { status: 200 });

  if (typeof refreshToken === "string" && refreshToken.length > 0) {
    setRefreshCookie(response, req, refreshToken);
  }

  return response;
}
