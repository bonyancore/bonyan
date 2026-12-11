import { getApiBaseUrl } from './config';

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  errors?: Record<string, string[]>;
}

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;
  readonly code: string | undefined;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Request failed with status ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
    this.code = problem.code ?? problem.title;
  }
}

export class PreconditionFailedError extends ApiError {
  readonly currentEtag: string | null;

  constructor(problem: ProblemDetails, currentEtag: string | null) {
    super(412, problem);
    this.name = 'PreconditionFailedError';
    this.currentEtag = currentEtag;
  }
}

export class RateLimitError extends ApiError {
  readonly retryAfterSeconds: number | null;

  constructor(problem: ProblemDetails, retryAfterSeconds: number | null) {
    super(429, problem);
    this.name = 'RateLimitError';
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

export class NetworkError extends Error {
  readonly isTimeout: boolean;
  readonly isCancelled: boolean;

  constructor(
    message: string,
    options: { isTimeout?: boolean; isCancelled?: boolean; cause?: unknown } = {},
  ) {
    super(message, options.cause !== undefined ? { cause: options.cause } : undefined);
    this.name = 'NetworkError';
    this.isTimeout = options.isTimeout ?? false;
    this.isCancelled = options.isCancelled ?? false;
  }
}

export type QueryParamPrimitive = string | number | boolean | null | undefined;
export type QueryParams = Record<string, QueryParamPrimitive | QueryParamPrimitive[]>;

export interface ApiRequestOptions extends Omit<RequestInit, 'body'> {
  body?: unknown;
  query?: QueryParams;
  ifMatch?: string;
  idempotencyKey?: string;
  skipAuth?: boolean;
  timeoutMs?: number;
  requestId?: string;
}

export interface ApiResponse<T> {
  data: T;
  etag: string | null;
}

type TokenProvider = () => string | null | Promise<string | null>;
type RefreshHandler = () => Promise<string | null>;
type SessionExpiredHandler = () => void | Promise<void>;

let getAccessToken: TokenProvider = () => null;
let refreshAccessToken: RefreshHandler | null = null;
let onSessionExpired: SessionExpiredHandler | null = null;
let inFlightRefresh: Promise<string | null> | null = null;

export function configureApiAuth(
  tokenProvider: TokenProvider,
  onRefresh?: RefreshHandler,
  onExpired?: SessionExpiredHandler,
) {
  getAccessToken = tokenProvider;
  refreshAccessToken = onRefresh ?? null;
  onSessionExpired = onExpired ?? null;
  inFlightRefresh = null;
}

export function resetApiAuth() {
  getAccessToken = () => null;
  refreshAccessToken = null;
  onSessionExpired = null;
  inFlightRefresh = null;
}

async function runCoordinatedRefresh(): Promise<string | null> {
  if (!refreshAccessToken) {
    return null;
  }
  if (!inFlightRefresh) {
    inFlightRefresh = refreshAccessToken().finally(() => {
      inFlightRefresh = null;
    });
  }
  return inFlightRefresh;
}

export function serializeQuery(query?: QueryParams): string {
  if (!query) {
    return '';
  }
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null) {
      continue;
    }
    if (Array.isArray(value)) {
      for (const item of value) {
        if (item !== undefined && item !== null) {
          params.append(key, String(item));
        }
      }
    } else {
      params.append(key, String(value));
    }
  }
  const str = params.toString();
  return str ? `?${str}` : '';
}

function generateRequestId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

function parseRetryAfter(value: string | null): number | null {
  if (!value) {
    return null;
  }
  const seconds = Number(value);
  if (Number.isFinite(seconds) && seconds >= 0) {
    return seconds;
  }
  const date = Date.parse(value);
  if (Number.isNaN(date)) {
    return null;
  }
  return Math.max(0, Math.ceil((date - Date.now()) / 1000));
}

async function toApiError(res: Response): Promise<ApiError> {
  const problem = await parseProblem(res);
  if (res.status === 412) {
    return new PreconditionFailedError(problem, res.headers.get('ETag'));
  }
  if (res.status === 429) {
    return new RateLimitError(problem, parseRetryAfter(res.headers.get('Retry-After')));
  }
  return new ApiError(res.status, problem);
}

async function parseProblem(res: Response): Promise<ProblemDetails> {
  const contentType = res.headers.get('content-type') ?? '';
  if (
    contentType.includes('application/json') ||
    contentType.includes('application/problem+json')
  ) {
    try {
      return (await res.json()) as ProblemDetails;
    } catch {
      return { status: res.status, title: res.statusText };
    }
  }
  return { status: res.status, title: res.statusText };
}

async function fetchWithTimeoutAndCancellation(
  url: string,
  init: RequestInit,
  timeoutMs: number,
  callerSignal?: AbortSignal | null,
): Promise<Response> {
  if (callerSignal?.aborted) {
    throw new NetworkError('Request was cancelled.', { isCancelled: true });
  }

  const controller = new AbortController();
  let timedOut = false;

  const timer = setTimeout(() => {
    timedOut = true;
    controller.abort();
  }, timeoutMs);

  const onCallerAbort = () => {
    controller.abort();
  };

  callerSignal?.addEventListener('abort', onCallerAbort, { once: true });

  try {
    return await fetch(url, { ...init, signal: controller.signal });
  } catch (error) {
    if (timedOut) {
      throw new NetworkError(`Request timed out after ${timeoutMs}ms.`, {
        isTimeout: true,
        cause: error,
      });
    }
    if (callerSignal?.aborted || (error instanceof Error && error.name === 'AbortError')) {
      throw new NetworkError('Request was cancelled.', {
        isCancelled: true,
        cause: error,
      });
    }
    throw new NetworkError(
      error instanceof Error ? error.message : 'Unable to reach the server.',
      { cause: error },
    );
  } finally {
    clearTimeout(timer);
    callerSignal?.removeEventListener('abort', onCallerAbort);
  }
}

export async function apiRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<ApiResponse<T>> {
  const {
    body,
    query,
    ifMatch,
    idempotencyKey,
    skipAuth = false,
    timeoutMs = 15_000,
    requestId,
    headers: customHeaders,
    signal: callerSignal,
    ...rest
  } = options;

  const resolvedRequestId = requestId ?? generateRequestId();

  const buildHeaders = async (overrideToken?: string | null): Promise<Headers> => {
    const headers = new Headers(customHeaders);
    if (!headers.has('X-Request-Id')) {
      headers.set('X-Request-Id', resolvedRequestId);
    }
    if (body !== undefined && !headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json');
    }
    if (ifMatch) {
      headers.set('If-Match', ifMatch);
    }
    if (idempotencyKey) {
      headers.set('Idempotency-Key', idempotencyKey);
    }
    if (!skipAuth) {
      const token = overrideToken !== undefined ? overrideToken : await getAccessToken();
      if (token) {
        headers.set('Authorization', `Bearer ${token}`);
      }
    }
    return headers;
  };

  const normalizedPath = path.startsWith('/') ? path : `/${path}`;
  const url = `${getApiBaseUrl()}${normalizedPath}${serializeQuery(query)}`;
  const serializedBody = body !== undefined ? JSON.stringify(body) : undefined;

  let res = await fetchWithTimeoutAndCancellation(
    url,
    { ...rest, headers: await buildHeaders(), body: serializedBody },
    timeoutMs,
    callerSignal,
  );

  if (res.status === 401 && !skipAuth) {
    if (refreshAccessToken) {
      let newToken: string | null = null;
      try {
        newToken = await runCoordinatedRefresh();
      } catch (refreshError) {
        if (refreshError instanceof NetworkError) {
          throw refreshError;
        }
        await onSessionExpired?.();
        throw new ApiError(401, await parseProblem(res));
      }

      if (newToken) {
        res = await fetchWithTimeoutAndCancellation(
          url,
          { ...rest, headers: await buildHeaders(newToken), body: serializedBody },
          timeoutMs,
          callerSignal,
        );
        if (res.status === 401) {
          await onSessionExpired?.();
        }
      } else {
        await onSessionExpired?.();
      }
    } else {
      await onSessionExpired?.();
    }
  }

  if (!res.ok) {
    throw await toApiError(res);
  }

  const etag = res.headers.get('ETag');
  if (res.status === 204 || res.headers.get('content-length') === '0') {
    return { data: undefined as T, etag };
  }

  const data = (await res.json()) as T;
  return { data, etag };
}
