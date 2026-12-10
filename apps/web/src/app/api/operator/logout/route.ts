import { NextRequest, NextResponse } from "next/server";
import { assertSameOrigin } from "@/lib/security/bff-origin";
import { deleteOperatorCookies } from "@/lib/security/operator-cookies";

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;

  const response = NextResponse.json({ ok: true }, { status: 200 });
  deleteOperatorCookies(response, req);
  return response;
}
