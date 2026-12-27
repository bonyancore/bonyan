import { isIP } from "node:net";
import type { NextRequest } from "next/server";

/**
 * Explicit hosting integration boundary for the BFF client IP.
 *
 * The current runtime and repository have no selected hosting provider or
 * trusted proxy topology, so no default source is registered and every call
 * fails closed (returns null). A future hosting integration must register a
 * source that only returns a client IP established by the trusted deployment
 * path. Inbound X-Forwarded-For values are never trusted here.
 */
export interface TrustedClientIpSource {
  resolveClientIp(req: NextRequest): string | null;
}

let trustedClientIpSource: TrustedClientIpSource | null = null;

export function registerTrustedClientIpSource(source: TrustedClientIpSource | null): void {
  trustedClientIpSource = source;
}

export function resolveTrustedClientIp(req: NextRequest): string | null {
  if (!trustedClientIpSource) {
    return null;
  }

  const candidate = trustedClientIpSource.resolveClientIp(req);
  if (!candidate) {
    return null;
  }

  const trimmed = candidate.trim();
  return isIP(trimmed) === 0 ? null : trimmed;
}
