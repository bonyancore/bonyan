import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  ApiError,
  apiRequest,
  configureApiAuth,
  configureApiLocale,
  configureApiProblemHandler,
  serializeQuery,
} from "./client";
import { getApiBaseUrl } from "./config";
import { openapiRequest } from "./openapi";

describe("getApiBaseUrl", () => {
  const originalEnv = process.env;

  beforeEach(() => {
    process.env = { ...originalEnv };
  });

  afterEach(() => {
    process.env = originalEnv;
  });

  it("falls back to localhost:5000 in non-production", () => {
    delete process.env.NEXT_PUBLIC_API_URL;
    (process.env as Record<string, string | undefined>).NODE_ENV = "test";
    expect(getApiBaseUrl()).toBe("http://localhost:5000");
  });

  it("throws in production when NEXT_PUBLIC_API_URL is missing", () => {
    delete process.env.NEXT_PUBLIC_API_URL;
    (process.env as Record<string, string | undefined>).NODE_ENV = "production";
    expect(() => getApiBaseUrl()).toThrow(/NEXT_PUBLIC_API_URL is required/);
  });

  it("throws when NEXT_PUBLIC_API_URL is invalid", () => {
    process.env.NEXT_PUBLIC_API_URL = "not-a-url";
    expect(() => getApiBaseUrl()).toThrow(/Invalid NEXT_PUBLIC_API_URL/);
  });

  it("strips trailing slashes from valid URLs", () => {
    process.env.NEXT_PUBLIC_API_URL = "https://api.bonyan.test///";
    expect(getApiBaseUrl()).toBe("https://api.bonyan.test");
  });
});

describe("serializeQuery", () => {
  it("serializes primitives and arrays while skipping nullish values", () => {
    expect(
      serializeQuery({
        page: 1,
        search: "steel",
        empty: undefined,
        nothing: null,
        tag: ["a", "b"],
      }),
    ).toBe("?page=1&search=steel&tag=a&tag=b");
  });
});

describe("apiRequest & openapiRequest", () => {
  const fetchMock = vi.fn<typeof fetch>();

  beforeEach(() => {
    vi.stubGlobal("fetch", fetchMock);
    configureApiAuth(() => "initial-token");
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    fetchMock.mockReset();
    configureApiAuth(() => null);
    configureApiLocale(() => "ar");
    configureApiProblemHandler(null);
  });

  it("calls GET /api/v1/platform/auth/me with typed OpenAPI wrapper", async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          id: "u1",
          email: "owner@bonyan.test",
          tenantId: "t1",
        }),
        {
          status: 200,
          headers: { "content-type": "application/json", ETag: '"v1"' },
        },
      ),
    );

    const res = await openapiRequest("/api/v1/platform/auth/me", "get");
    expect(res.etag).toBe('"v1"');
    expect(res.data).toMatchObject({ id: "u1", email: "owner@bonyan.test" });

    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("http://localhost:5000/api/v1/platform/auth/me");
    const headers = init?.headers as Headers;
    expect(headers.get("Authorization")).toBe("Bearer initial-token");
    expect(headers.get("X-Request-Id")).toBeTruthy();
  });

  it("handles 204 No Content without parsing JSON", async () => {
    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }));
    const res = await apiRequest<void>("/platform/notifications/read-all", {
      method: "POST",
    });
    expect(res.data).toBeUndefined();
  });

  it("throws typed ApiError on Problem Details responses", async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          title: "Validation Failed",
          status: 400,
          detail: "Invalid payload",
        }),
        {
          status: 400,
          headers: { "content-type": "application/problem+json" },
        },
      ),
    );

    await expect(apiRequest("/test")).rejects.toMatchObject({
      name: "ApiError",
      status: 400,
      message: "Invalid payload",
    });
  });

  it("propagates network errors", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("Failed to fetch"));
    await expect(apiRequest("/test")).rejects.toThrow("Failed to fetch");
  });

  it("deduplicates concurrent 401 refresh calls", async () => {
    const onRefresh = vi.fn(async () => "refreshed-token");
    configureApiAuth(() => "expired-token", onRefresh);

    fetchMock
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ ok: 1 }), {
          status: 200,
          headers: { "content-type": "application/json" },
        }),
      )
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ ok: 2 }), {
          status: 200,
          headers: { "content-type": "application/json" },
        }),
      );

    const [r1, r2] = await Promise.all([
      apiRequest<{ ok: number }>("/a"),
      apiRequest<{ ok: number }>("/b"),
    ]);

    expect(onRefresh).toHaveBeenCalledTimes(1);
    expect(r1.data.ok).toBe(1);
    expect(r2.data.ok).toBe(2);
  });

  it("extracts ProblemDetails.code, Retry-After, and invokes global problem handler", async () => {
    const onProblem = vi.fn();
    configureApiProblemHandler(onProblem);

    fetchMock.mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          title: "Too Many Requests",
          status: 429,
          code: "platform.rate_limited",
          detail: "Slow down",
        }),
        {
          status: 429,
          headers: {
            "content-type": "application/problem+json",
            "Retry-After": "42",
          },
        },
      ),
    );

    let caught: unknown;
    try {
      await apiRequest("/test");
    } catch (err) {
      caught = err;
    }

    expect(caught).toBeInstanceOf(ApiError);
    const apiErr = caught as ApiError;
    expect(apiErr.code).toBe("platform.rate_limited");
    expect(apiErr.retryAfter).toBe(42);
    expect(apiErr.isRetryable).toBe(true);
    expect(onProblem).toHaveBeenCalledWith(apiErr);
  });

  it("sends Idempotency-Key and Accept-Language headers", async () => {
    configureApiLocale(() => "en");
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ id: "1" }), {
        status: 201,
        headers: { "content-type": "application/json" },
      }),
    );

    await apiRequest("/items", {
      method: "POST",
      body: { name: "Test" },
      idempotent: "stable-key-123",
    });

    const [, init] = fetchMock.mock.calls[0];
    const headers = init?.headers as Headers;
    expect(headers.get("Idempotency-Key")).toBe("stable-key-123");
    expect(headers.get("Accept-Language")).toBe("en");
  });
});
