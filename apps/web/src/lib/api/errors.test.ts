import { describe, expect, it } from "vitest";
import fs from "node:fs";
import path from "node:path";
import { ApiError } from "./client";
import {
  getRetryAfterSeconds,
  isPlatformErrorCode,
  isProcurementErrorCode,
  PLATFORM_ERROR_KEYS,
  PROCUREMENT_ERROR_KEYS,
  resolveErrorKey,
} from "./errors";
import enMessages from "../../../messages/en.json";
import arMessages from "../../../messages/ar.json";

describe("errors map", () => {
  it("resolves every known platform error code to its i18n key", () => {
    for (const [code, key] of Object.entries(PLATFORM_ERROR_KEYS)) {
      const err = new ApiError(400, { code, status: 400 });
      expect(isPlatformErrorCode(code)).toBe(true);
      expect(resolveErrorKey(err)).toBe(key);
    }
  });

  it("falls back by HTTP status when code is missing or unknown", () => {
    expect(resolveErrorKey(new ApiError(0, { status: 0 }))).toBe("http.network");
    expect(resolveErrorKey(new ApiError(401, { status: 401 }))).toBe("http.401");
    expect(resolveErrorKey(new ApiError(403, { status: 403 }))).toBe("http.403");
    expect(resolveErrorKey(new ApiError(404, { status: 404 }))).toBe("http.404");
    expect(resolveErrorKey(new ApiError(408, { status: 408 }))).toBe("http.timeout");
    expect(resolveErrorKey(new ApiError(409, { status: 409 }))).toBe("http.409");
    expect(resolveErrorKey(new ApiError(412, { status: 412 }))).toBe("http.412");
    expect(resolveErrorKey(new ApiError(422, { status: 422 }))).toBe("http.422");
    expect(resolveErrorKey(new ApiError(423, { status: 423 }))).toBe("http.423");
    expect(resolveErrorKey(new ApiError(428, { status: 428 }))).toBe("http.428");
    expect(resolveErrorKey(new ApiError(429, { status: 429 }))).toBe("http.429");
    expect(resolveErrorKey(new ApiError(503, { status: 503 }))).toBe("http.500");
    expect(resolveErrorKey(new ApiError(418, { code: "unknown.code" }))).toBe("http.unknown");
    expect(resolveErrorKey(new Error("boom"))).toBe("http.unknown");
  });

  it("extracts retryAfter seconds from ApiError", () => {
    expect(getRetryAfterSeconds(new ApiError(429, { status: 429 }, 15))).toBe(15);
    expect(getRetryAfterSeconds(new Error("boom"))).toBeUndefined();
  });

  it("has non-empty en and ar translations for every error key", () => {
    const enPlatform = enMessages.errors.platform as Record<string, string>;
    const arPlatform = arMessages.errors.platform as Record<string, string>;

    for (const code of Object.keys(PLATFORM_ERROR_KEYS)) {
      const slug = code.replace(/^platform\./, "");
      expect(enPlatform[slug]).toBeTruthy();
      expect(arPlatform[slug]).toBeTruthy();
    }

    const enHttp = enMessages.errors.http as Record<string, string>;
    const arHttp = arMessages.errors.http as Record<string, string>;
    for (const key of Object.keys(enHttp)) {
      expect(enHttp[key]).toBeTruthy();
      expect(arHttp[key]).toBeTruthy();
    }

    const enProcurement = enMessages.errors.procurement as Record<string, string>;
    const arProcurement = arMessages.errors.procurement as Record<string, string>;
    for (const [code, key] of Object.entries(PROCUREMENT_ERROR_KEYS)) {
      const slug = code.replace(/^procurement\./, "");
      expect(isProcurementErrorCode(code)).toBe(true);
      expect(resolveErrorKey(new ApiError(400, { code, status: 400 }))).toBe(key);
      expect(enProcurement[slug]).toBeTruthy();
      expect(arProcurement[slug]).toBeTruthy();
    }
  });

  it("covers every constant in backend PlatformErrorCodes.cs", () => {
    const csPath = path.resolve(
      __dirname,
      "../../../../../backend/src/Modules/Platform/Platform.Contracts/PlatformErrorCodes.cs",
    );
    const content = fs.readFileSync(csPath, "utf8");
    const matches = [...content.matchAll(/=\s*"(platform\.[^"]+)"/g)].map((m) => m[1]);
    expect(matches.length).toBeGreaterThan(50);
    for (const code of matches) {
      expect(code in PLATFORM_ERROR_KEYS, `Missing error code in frontend map: ${code}`).toBe(true);
    }
  });
});
