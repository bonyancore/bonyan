import { NextRequest, NextResponse } from "next/server";
import { afterEach, describe, expect, it, vi } from "vitest";
import { POST as loginPost } from "@/app/api/auth/login/route";
import { POST as refreshPost } from "@/app/api/auth/refresh/route";
import { POST as operatorLoginPost } from "@/app/api/operator/login/route";
import {
  buildForwardedHeaders,
  deleteRefreshCookie,
} from "./bff-cookies";
import {
  registerTrustedClientIpSource,
  resolveTrustedClientIp,
} from "./bff-client-ip";
import { buildUpstreamErrorResponse } from "./bff-responses";

describe("BFF client IP forwarding boundary", () => {
  afterEach(() => {
    registerTrustedClientIpSource(null);
    vi.restoreAllMocks();
  });

  it("does not copy client-controlled inbound X-Forwarded-For by default", () => {
    const req = new NextRequest("https://app.bonyan.example/api/auth/login", {
      method: "POST",
      headers: {
        "x-forwarded-for": "203.0.113.7",
        "user-agent": "test-agent",
      },
    });

    expect(resolveTrustedClientIp(req)).toBeNull();
    const headers = buildForwardedHeaders(req);
    expect(headers["X-Forwarded-For"]).toBeUndefined();
    expect(headers["User-Agent"]).toBe("test-agent");
  });

  it("forwards only a trusted source value when an explicit source is registered", () => {
    registerTrustedClientIpSource({
      resolveClientIp: () => "198.51.100.9",
    });
    const req = new NextRequest("https://app.bonyan.example/api/auth/login", {
      method: "POST",
      headers: { "x-forwarded-for": "203.0.113.7" },
    });

    expect(buildForwardedHeaders(req)["X-Forwarded-For"]).toBe("198.51.100.9");
  });

  it("rejects malformed trusted source values", () => {
    registerTrustedClientIpSource({
      resolveClientIp: () => "not-an-ip",
    });
    const req = new NextRequest("https://app.bonyan.example/api/auth/login");

    expect(resolveTrustedClientIp(req)).toBeNull();
    expect(buildForwardedHeaders(req)["X-Forwarded-For"]).toBeUndefined();
  });
});

describe("BFF upstream 429 preservation", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    delete process.env.NEXT_PUBLIC_API_URL;
  });

  const problemBody = JSON.stringify({
    type: "https://construction.example.com/errors/rate-limit-exceeded",
    title: "rate_limit_exceeded",
    status: 429,
    detail: "Too many requests. Please wait before retrying.",
    code: "rate_limit_exceeded",
  });

  function okUpstream429(): Response {
    return new Response(problemBody, {
      status: 429,
      headers: {
        "content-type": "application/problem+json",
        "retry-after": "120",
      },
    });
  }

  it("helper preserves status, content type, Retry-After and raw body", async () => {
    const upstream = okUpstream429();
    const res = buildUpstreamErrorResponse(upstream, problemBody, {});
    expect(res.status).toBe(429);
    expect(res.headers.get("content-type")).toBe("application/problem+json");
    expect(res.headers.get("retry-after")).toBe("120");
    expect(await res.text()).toBe(problemBody);
  });

  it("tenant login route preserves upstream 429", async () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test";
    vi.stubGlobal("fetch", vi.fn(async () => okUpstream429()));
    const req = new NextRequest("https://app.bonyan.example/api/auth/login", {
      method: "POST",
      headers: {
        origin: "https://app.bonyan.example",
        "content-type": "application/json",
      },
      body: JSON.stringify({ email: "user@example.com", password: "bad" }),
    });

    const res = await loginPost(req);
    expect(res.status).toBe(429);
    expect(res.headers.get("content-type")).toBe("application/problem+json");
    expect(res.headers.get("retry-after")).toBe("120");
    expect(await res.text()).toBe(problemBody);
  });

  it("refresh route preserves upstream 429 and does not delete the refresh cookie", async () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test";
    vi.stubGlobal("fetch", vi.fn(async () =>
      new Response(problemBody, {
        status: 429,
        headers: {
          "content-type": "application/problem+json",
          "retry-after": "90",
        },
      }),
    ));
    const req = new NextRequest("https://app.bonyan.example/api/auth/refresh", {
      method: "POST",
      headers: {
        origin: "https://app.bonyan.example",
        cookie: "__Host-bonyan_rt=existing-token",
      },
    });

    const res = await refreshPost(req);
    expect(res.status).toBe(429);
    expect(res.headers.get("content-type")).toBe("application/problem+json");
    expect(res.headers.get("retry-after")).toBe("90");
    expect(await res.text()).toBe(problemBody);
    expect(res.headers.getSetCookie()).toEqual([]);
  });

  it("refresh route still deletes the refresh cookie on 401", async () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test";
    vi.stubGlobal("fetch", vi.fn(async () =>
      new Response(JSON.stringify({ title: "Invalid refresh token" }), {
        status: 401,
        headers: { "content-type": "application/json" },
      }),
    ));
    const req = new NextRequest("https://app.bonyan.example/api/auth/refresh", {
      method: "POST",
      headers: {
        origin: "https://app.bonyan.example",
        cookie: "__Host-bonyan_rt=existing-token",
      },
    });

    const res = await refreshPost(req);
    expect(res.status).toBe(401);
    const cookies = res.headers.getSetCookie();
    expect(cookies.some((c) => c.startsWith("__Host-bonyan_rt=") && c.includes("Max-Age=0"))).toBe(true);
  });

  it("refresh route still sets the refresh cookie on success", async () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test";
    vi.stubGlobal("fetch", vi.fn(async () =>
      new Response(JSON.stringify({ accessToken: "a", refreshToken: "next-token", expiresIn: 900 }), {
        status: 200,
        headers: { "content-type": "application/json" },
      }),
    ));
    const req = new NextRequest("https://app.bonyan.example/api/auth/refresh", {
      method: "POST",
      headers: {
        origin: "https://app.bonyan.example",
        cookie: "__Host-bonyan_rt=existing-token",
      },
    });

    const res = await refreshPost(req);
    expect(res.status).toBe(200);
    const cookies = res.headers.getSetCookie();
    expect(cookies.some((c) => c.startsWith("__Host-bonyan_rt=next-token"))).toBe(true);
    const body = (await res.json()) as Record<string, unknown>;
    expect(body.refreshToken).toBeUndefined();
  });

  it("operator login route preserves upstream 429", async () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test";
    vi.stubGlobal("fetch", vi.fn(async () => okUpstream429()));
    const req = new NextRequest("https://app.bonyan.example/api/operator/login", {
      method: "POST",
      headers: {
        origin: "https://app.bonyan.example",
        "content-type": "application/json",
      },
      body: JSON.stringify({
        email: "operator@example.com",
        password: "bad",
        totpCode: "000000",
      }),
    });

    const res = await operatorLoginPost(req);
    expect(res.status).toBe(429);
    expect(res.headers.get("content-type")).toBe("application/problem+json");
    expect(res.headers.get("retry-after")).toBe("120");
    expect(await res.text()).toBe(problemBody);
  });

  it("deleteRefreshCookie remains unchanged for explicit 401 handling", () => {
    const req = new NextRequest("https://app.bonyan.example/api/auth/refresh");
    const res = NextResponse.json({}, { status: 401 });
    deleteRefreshCookie(res, req);
    expect(res.headers.getSetCookie().some((c) => c.includes("Max-Age=0"))).toBe(true);
  });
});
