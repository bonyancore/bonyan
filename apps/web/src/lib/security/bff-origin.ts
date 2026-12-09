import { NextRequest, NextResponse } from "next/server";

/**
 * Verifies that mutating BFF requests originate from the same host
 * as defense-in-depth alongside SameSite=Lax cookies.
 */
export function assertSameOrigin(req: NextRequest): NextResponse | null {
  const origin = req.headers.get("origin");
  if (!origin) {
    return null;
  }

  try {
    const originUrl = new URL(origin);
    const expectedHost = req.headers.get("host") ?? req.nextUrl.host;
    if (originUrl.host !== expectedHost) {
      return NextResponse.json(
        { title: "Cross-origin request forbidden", status: 403 },
        { status: 403 },
      );
    }
  } catch {
    return NextResponse.json(
      { title: "Invalid Origin header", status: 403 },
      { status: 403 },
    );
  }

  return null;
}
