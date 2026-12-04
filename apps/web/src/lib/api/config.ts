const DEV_FALLBACK_API_URL = "http://localhost:5000";

/**
 * Returns the validated backend API base URL without a trailing slash.
 * Fails fast in production if NEXT_PUBLIC_API_URL is missing or invalid.
 */
export function getApiBaseUrl(): string {
  const raw = process.env.NEXT_PUBLIC_API_URL?.trim();
  const isProd = process.env.NODE_ENV === "production";

  if (!raw) {
    if (isProd) {
      throw new Error(
        "NEXT_PUBLIC_API_URL is required in production and cannot fall back to localhost.",
      );
    }
    return DEV_FALLBACK_API_URL;
  }

  let parsed: URL;
  try {
    parsed = new URL(raw);
  } catch {
    throw new Error(`Invalid NEXT_PUBLIC_API_URL: "${raw}" is not a valid URL.`);
  }

  if (parsed.protocol !== "http:" && parsed.protocol !== "https:") {
    throw new Error(
      `Invalid NEXT_PUBLIC_API_URL: "${raw}" must use http or https protocol.`,
    );
  }

  return raw.replace(/\/+$/, "");
}
