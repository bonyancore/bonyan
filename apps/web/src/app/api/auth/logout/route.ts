import { NextRequest, NextResponse } from "next/server";
import { getApiBaseUrl } from "@/lib/api/config";
import { assertSameOrigin } from "@/lib/security/bff-origin";

const REFRESH_COOKIE = "bonyan_refresh_token";

export async function POST(req: NextRequest) {
  const originError = assertSameOrigin(req);
  if (originError) return originError;
  const authHeader = req.headers.get("authorization");
  const apiBase = getApiBaseUrl();

  if (authHeader) {
    try {
      await fetch(`${apiBase}/api/v1/platform/auth/logout`, {
        method: "POST",
        headers: {
          Authorization: authHeader,
          Accept: "application/json",
        },
      });
    } catch {
      // Best-effort upstream logout; always clear local session cookie
    }
  }

  const response = NextResponse.json({ ok: true }, { status: 200 });
  response.cookies.delete(REFRESH_COOKIE);
  return response;
}
