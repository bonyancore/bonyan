import { NextRequest, NextResponse } from "next/server";
import { describe, expect, it } from "vitest";
import {
  deleteRefreshCookie,
  getRefreshCookieName,
  setRefreshCookie,
} from "./bff-cookies";
import { assertSameOrigin } from "./bff-origin";
import {
  deleteOperatorCookies,
  getOperatorMetaCookieName,
  getOperatorTokenCookieName,
} from "./operator-cookies";

describe("bff-cookies and operator-cookies", () => {
  it("uses __Host- cookie names on HTTPS and plain names on HTTP", () => {
    const httpsReq = new NextRequest("https://app.bonyan.example/api/auth/refresh");
    const httpReq = new NextRequest("http://localhost:3000/api/auth/refresh");

    expect(getRefreshCookieName(httpsReq)).toBe("__Host-bonyan_rt");
    expect(getRefreshCookieName(httpReq)).toBe("bonyan_rt");
    expect(getOperatorTokenCookieName(httpsReq)).toBe("__Host-bonyan_op");
    expect(getOperatorTokenCookieName(httpReq)).toBe("bonyan_op");
    expect(getOperatorMetaCookieName(httpsReq)).toBe("__Host-bonyan_op_meta");
    expect(getOperatorMetaCookieName(httpReq)).toBe("bonyan_op_meta");
  });

  it("deletes __Host- refresh cookie with Secure, Path=/, HttpOnly, SameSite=Lax, Max-Age=0 on HTTPS", () => {
    const httpsReq = new NextRequest("https://app.bonyan.example/api/auth/logout", {
      method: "POST",
      headers: { "x-forwarded-proto": "https" },
    });
    const res = NextResponse.json({ ok: true });
    deleteRefreshCookie(res, httpsReq);

    const setCookies = res.headers.getSetCookie();
    const hostCookie = setCookies.find((c) => c.startsWith("__Host-bonyan_rt="));
    expect(hostCookie).toBeDefined();
    expect(hostCookie).toContain("__Host-bonyan_rt=;");
    expect(hostCookie).toContain("Max-Age=0");
    expect(hostCookie).toContain("Path=/");
    expect(hostCookie).toContain("HttpOnly");
    expect(hostCookie).toContain("Secure");
    expect(hostCookie?.toLowerCase()).toContain("samesite=lax");
  });

  it("deletes __Host- operator cookies with Secure, Path=/, HttpOnly, SameSite=Strict, Max-Age=0 on HTTPS", () => {
    const httpsReq = new NextRequest("https://app.bonyan.example/api/operator/logout", {
      method: "POST",
      headers: { "x-forwarded-proto": "https" },
    });
    const res = NextResponse.json({ ok: true });
    deleteOperatorCookies(res, httpsReq);

    const setCookies = res.headers.getSetCookie();
    const hostOp = setCookies.find((c) => c.startsWith("__Host-bonyan_op="));
    const hostMeta = setCookies.find((c) => c.startsWith("__Host-bonyan_op_meta="));

    for (const cookie of [hostOp, hostMeta]) {
      expect(cookie).toBeDefined();
      expect(cookie).toContain("Max-Age=0");
      expect(cookie).toContain("Path=/");
      expect(cookie).toContain("HttpOnly");
      expect(cookie).toContain("Secure");
      expect(cookie?.toLowerCase()).toContain("samesite=strict");
    }
  });

  it("clears legacy refresh cookie once when setting new refresh cookie", () => {
    const req = new NextRequest("https://app.bonyan.example/api/auth/login", {
      headers: { cookie: "bonyan_refresh_token=old-legacy" },
    });
    const res = NextResponse.json({ ok: true });
    setRefreshCookie(res, req, "new-token");

    const setCookies = res.headers.getSetCookie();
    const legacy = setCookies.find((c) => c.startsWith("bonyan_refresh_token="));
    expect(legacy).toBeDefined();
    expect(legacy).toContain("Max-Age=0");
  });
});

describe("assertSameOrigin", () => {
  it("rejects state-changing requests missing Origin unless Sec-Fetch-Site is same-origin", () => {
    const missingBoth = new NextRequest("https://app.bonyan.example/api/auth/logout", {
      method: "POST",
    });
    expect(assertSameOrigin(missingBoth)?.status).toBe(403);

    const crossSite = new NextRequest("https://app.bonyan.example/api/auth/logout", {
      method: "POST",
      headers: { "sec-fetch-site": "cross-site" },
    });
    expect(assertSameOrigin(crossSite)?.status).toBe(403);

    const sameOriginFetch = new NextRequest("https://app.bonyan.example/api/auth/logout", {
      method: "POST",
      headers: { "sec-fetch-site": "same-origin" },
    });
    expect(assertSameOrigin(sameOriginFetch)).toBeNull();

    const getReq = new NextRequest("https://app.bonyan.example/api/operator/session", {
      method: "GET",
    });
    expect(assertSameOrigin(getReq)).toBeNull();
  });
});
