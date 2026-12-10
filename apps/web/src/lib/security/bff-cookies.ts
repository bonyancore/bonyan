import type { NextRequest, NextResponse } from "next/server";

const DEV_REFRESH_COOKIE = "bonyan_rt";
const PROD_REFRESH_COOKIE = "__Host-bonyan_rt";
const LEGACY_REFRESH_COOKIE = "bonyan_refresh_token";

export function isHttpsRequest(req: NextRequest): boolean {
  return (
    req.nextUrl.protocol === "https:" ||
    req.headers.get("x-forwarded-proto") === "https"
  );
}

export function getRefreshCookieName(req: NextRequest): string {
  return isHttpsRequest(req) ? PROD_REFRESH_COOKIE : DEV_REFRESH_COOKIE;
}

export function readRefreshCookie(req: NextRequest): string | undefined {
  return (
    req.cookies.get(PROD_REFRESH_COOKIE)?.value ??
    req.cookies.get(DEV_REFRESH_COOKIE)?.value
  );
}

export function hasAnyRefreshCookie(req: NextRequest): boolean {
  return (
    req.cookies.has(PROD_REFRESH_COOKIE) ||
    req.cookies.has(DEV_REFRESH_COOKIE)
  );
}

export function setRefreshCookie(res: NextResponse, req: NextRequest, token: string) {
  const secure = isHttpsRequest(req);
  res.cookies.set(getRefreshCookieName(req), token, {
    httpOnly: true,
    secure,
    sameSite: "lax",
    path: "/",
    maxAge: 60 * 60 * 24 * 30,
  });
  if (req.cookies.has(LEGACY_REFRESH_COOKIE)) {
    res.cookies.set(LEGACY_REFRESH_COOKIE, "", {
      httpOnly: true,
      secure,
      sameSite: "lax",
      path: "/",
      maxAge: 0,
    });
  }
}

export function deleteRefreshCookie(res: NextResponse, req?: NextRequest) {
  const secure = req ? isHttpsRequest(req) : false;
  res.cookies.set(PROD_REFRESH_COOKIE, "", {
    httpOnly: true,
    secure: true,
    sameSite: "lax",
    path: "/",
    maxAge: 0,
  });
  res.cookies.set(DEV_REFRESH_COOKIE, "", {
    httpOnly: true,
    secure,
    sameSite: "lax",
    path: "/",
    maxAge: 0,
  });
  res.cookies.set(LEGACY_REFRESH_COOKIE, "", {
    httpOnly: true,
    secure,
    sameSite: "lax",
    path: "/",
    maxAge: 0,
  });
}

export function buildForwardedHeaders(req: NextRequest): Record<string, string> {
  const headers: Record<string, string> = {};
  const forwardedFor = req.headers.get("x-forwarded-for");
  if (forwardedFor) {
    headers["X-Forwarded-For"] = forwardedFor;
  }
  const userAgent = req.headers.get("user-agent");
  if (userAgent) {
    headers["User-Agent"] = userAgent;
  }
  return headers;
}
