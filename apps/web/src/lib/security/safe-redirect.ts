const DEFAULT_REDIRECT = "/dashboard";

/**
 * Validates a post-login redirect target so it stays strictly on-origin.
 * Rejects protocol-relative URLs (`//evil.com`), backslashes (`/\evil.com`),
 * and absolute URLs.
 */
export function getSafeRedirectPath(
  candidate: string | null | undefined,
  fallback = DEFAULT_REDIRECT,
): string {
  if (!candidate) {
    return fallback;
  }

  const trimmed = candidate.trim();
  if (!trimmed.startsWith("/") || trimmed.startsWith("//") || trimmed.startsWith("/\\")) {
    return fallback;
  }

  return trimmed;
}
