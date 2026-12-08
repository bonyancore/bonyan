const DEV_FALLBACK_API_URL = 'http://localhost:5000';

function isDevelopmentRuntime(): boolean {
  if (typeof __DEV__ === 'boolean') {
    return __DEV__;
  }
  return process.env.NODE_ENV !== 'production';
}

/**
 * Returns the validated backend API base URL without a trailing slash.
 * Fails fast outside development if EXPO_PUBLIC_API_URL is missing or invalid;
 * localhost is never shipped as a production fallback.
 */
export function getApiBaseUrl(): string {
  const raw = process.env.EXPO_PUBLIC_API_URL?.trim();
  const isDev = isDevelopmentRuntime();

  if (!raw) {
    if (!isDev) {
      throw new Error(
        'EXPO_PUBLIC_API_URL is required in staging/production builds and cannot fall back to localhost.',
      );
    }
    return DEV_FALLBACK_API_URL;
  }

  let parsed: URL;
  try {
    parsed = new URL(raw);
  } catch {
    throw new Error(`Invalid EXPO_PUBLIC_API_URL: "${raw}" is not a valid URL.`);
  }

  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    throw new Error(
      `Invalid EXPO_PUBLIC_API_URL: "${raw}" must use http or https protocol.`,
    );
  }

  if (!isDev && (parsed.hostname === 'localhost' || parsed.hostname === '127.0.0.1')) {
    throw new Error(
      `Invalid EXPO_PUBLIC_API_URL: "${raw}" cannot target localhost in non-development builds.`,
    );
  }

  return raw.replace(/\/+$/, '');
}
