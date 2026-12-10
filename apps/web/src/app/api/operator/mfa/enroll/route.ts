import { NextRequest, NextResponse } from "next/server";
import type { components } from "@contracts/openapi/v1";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";

type OperatorMfaEnrollRequest = components["schemas"]["OperatorMfaEnrollRequest"];

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  let body: OperatorMfaEnrollRequest;
  try {
    body = (await req.json()) as OperatorMfaEnrollRequest;
  } catch {
    return NextResponse.json(
      { title: "Invalid request body", status: 400 },
      { status: 400 },
    );
  }

  const apiBase = getApiBaseUrl();
  let upstream: Response;
  try {
    upstream = await fetch(`${apiBase}/operator/v1/auth/mfa/enroll`, {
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
  return NextResponse.json(data, { status: upstream.status });
}
