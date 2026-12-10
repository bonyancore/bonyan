import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/client";
import { refreshSessionWithBff } from "./api";
import { clearCoordinatorState } from "./session-coordinator";

describe("refreshSessionWithBff", () => {
  beforeEach(() => {
    clearCoordinatorState();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("returns null on 401 or 403", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 401 })),
    );
    await expect(refreshSessionWithBff()).resolves.toBeNull();

    clearCoordinatorState();
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => new Response(null, { status: 403 })),
    );
    await expect(refreshSessionWithBff()).resolves.toBeNull();
  });

  it("throws ApiError on 503 and network errors instead of returning null", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(
        async () =>
          new Response(JSON.stringify({ title: "Service Unavailable" }), {
            status: 503,
            headers: { "Retry-After": "5" },
          }),
      ),
    );
    await expect(refreshSessionWithBff()).rejects.toMatchObject({
      status: 503,
      retryAfter: 5,
    });

    clearCoordinatorState();
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => {
        throw new TypeError("Failed to fetch");
      }),
    );
    await expect(refreshSessionWithBff()).rejects.toBeInstanceOf(ApiError);
  });
});
