import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";

type OperatorMfaActivateRequest = components["schemas"]["OperatorMfaActivateRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  let body: OperatorMfaActivateRequest;
  try {
    body = (await req.json()) as OperatorMfaActivateRequest;
  } catch {
    return NextResponse.json(
      { title: "Invalid request body", status: 400 },
      { status: 400 },
    );
  }

  const apiBase = getApiBaseUrl();
  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/operator/v1/auth/mfa/activate`, {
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

  if (upstream.status === 204) {
    return new NextResponse(null, { status: 204 });
  }
  const text = await upstream.text();
  const data = text ? JSON.parse(text) : {};
  return NextResponse.json(data, { status: upstream.status });
}
