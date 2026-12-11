import { NextRequest, NextResponse } from "next/server";

const SAFE_METHODS = new Set(["GET", "HEAD", "OPTIONS"]);

export function assertSameOrigin(req: NextRequest): NextResponse | null {
  const origin = req.headers.get("origin");
  if (!origin) {
    if (!SAFE_METHODS.has(req.method.toUpperCase())) {
      const secFetchSite = req.headers.get("sec-fetch-site");
      if (secFetchSite !== "same-origin") {
        return NextResponse.json(
          { title: "Origin header required", status: 403 },
          { status: 403 },
        );
      }
    }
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
