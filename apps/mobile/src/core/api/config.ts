const DEV_FALLBACK_API_URL = 'http://localhost:5045';

function getExpoHostUri(): string | undefined {
  try {
    const Constants = require('expo-constants') as {
      default?: { expoConfig?: { hostUri?: string } };
      expoConfig?: { hostUri?: string };
    };
    const config = Constants.default ?? Constants;
    return config.expoConfig?.hostUri;
  } catch {
    return undefined;
  }
}

function isDevelopmentRuntime(): boolean {
  if (typeof __DEV__ === 'boolean') {
    return __DEV__;
  }
  return process.env.NODE_ENV !== 'production';
}

function getExpoHost(hostUri: string | undefined): string | undefined {
  if (!hostUri) {
    return undefined;
  }

  try {
    const parsed = new URL(hostUri.includes('://') ? hostUri : `http://${hostUri}`);
    if (parsed.hostname === 'localhost' || parsed.hostname === '127.0.0.1') {
      return undefined;
    }
    return parsed.hostname;
  } catch {
    return undefined;
  }
}

export function resolveLocalhostToExpoHost(
  raw: string,
  hostUri: string | undefined,
): string {
  const expoHost = getExpoHost(hostUri);
  if (!expoHost) {
    return raw;
  }

  const parsed = new URL(raw);
  if (parsed.hostname !== 'localhost' && parsed.hostname !== '127.0.0.1') {
    return raw;
  }

  parsed.hostname = expoHost;
  return parsed.toString().replace(/\/+$/, '');
}
/**
 * Returns the validated backend API base URL without a trailing slash.
 * Fails fast outside development if EXPO_PUBLIC_API_URL is missing or invalid;
 * localhost is never shipped as a production fallback.
 */
export function getApiBaseUrl(): string {
  const configuredUrl = process.env.EXPO_PUBLIC_API_URL?.trim();
  const isDev = isDevelopmentRuntime();

  if (!configuredUrl && !isDev) {
    throw new Error(
      'EXPO_PUBLIC_API_URL is required in staging/production builds and cannot fall back to localhost.',
    );
  }

  const raw = configuredUrl ?? DEV_FALLBACK_API_URL;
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

  return isDev
    ? resolveLocalhostToExpoHost(raw, getExpoHostUri())
    : raw.replace(/\/+$/, '');
}
