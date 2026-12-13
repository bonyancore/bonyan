import { describe, expect, it } from "vitest";
import { ApiError } from "./client";
import {
  isPlanningErrorCode,
  PLANNING_ERROR_KEYS,
  resolveErrorKey,
} from "./errors";
import enMessages from "../../../messages/en.json";
import arMessages from "../../../messages/ar.json";

describe("planning error map", () => {
  it("resolves every planning error code to its i18n key", () => {
    for (const [code, key] of Object.entries(PLANNING_ERROR_KEYS)) {
      expect(isPlanningErrorCode(code)).toBe(true);
      expect(resolveErrorKey(new ApiError(409, { code, status: 409 }))).toBe(key);
    }
  });

  it("prefers a planning code over the HTTP status fallback", () => {
    const error = new ApiError(409, { code: "planning.site_request_wrong_state", status: 409 });
    expect(resolveErrorKey(error)).toBe("planning.site_request_wrong_state");
  });

  it("still falls back by status for unknown planning-looking codes", () => {
    const error = new ApiError(409, { code: "planning.not_mapped_yet", status: 409 });
    expect(resolveErrorKey(error)).toBe("http.409");
  });

  it("has non-empty en and ar translations for every planning error key", () => {
    const enPlanning = enMessages.errors.planning as Record<string, string>;
    const arPlanning = arMessages.errors.planning as Record<string, string>;

    for (const code of Object.keys(PLANNING_ERROR_KEYS)) {
      const slug = code.replace(/^planning\./, "");
      expect(enPlanning[slug]).toBeTruthy();
      expect(arPlanning[slug]).toBeTruthy();
    }
  });
});
