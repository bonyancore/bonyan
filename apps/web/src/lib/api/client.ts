import { getApiBaseUrl } from "./config";

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  errors?: Record<string, string[]>;
}

const RETRYABLE_ERROR_STATUSES = new Set([0, 408, 429, 502, 503, 504]);

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;
  readonly code?: string;
  readonly retryAfter?: number;
  readonly isRetryable: boolean;

  constructor(status: number, problem: ProblemDetails, retryAfter?: number) {
    super(problem.detail ?? problem.title ?? `Request failed with status ${status}`);
    this.name = "ApiError";
    this.status = status;
    this.problem = problem;
    this.code = problem.code;
    this.retryAfter = retryAfter;
    this.isRetryable = RETRYABLE_ERROR_STATUSES.has(status);
  }

  get isUnauthorized(): boolean {
    return this.status === 401;
  }

  get isForbidden(): boolean {
    return this.status === 403;
  }

  get isNotFound(): boolean {
    return this.status === 404;
  }

  get isConflict(): boolean {
    return this.status === 409;
  }

  get isPreconditionFailed(): boolean {
    return this.status === 412;
  }

  get isValidationError(): boolean {
    return this.status === 422 || this.status === 400;
  }

  get isServerError(): boolean {
    return this.status >= 500;
  }

  get isTimeout(): boolean {
    return this.status === 408;
  }

  get isNetworkError(): boolean {
    return this.status === 0;
  }
}

export type QueryParamPrimitive = string | number | boolean | null | undefined;
export type QueryParams = Record<string, QueryParamPrimitive | QueryParamPrimitive[]>;

export interface ApiRequestOptions extends Omit<RequestInit, "body"> {
  body?: unknown;
  query?: QueryParams;
  ifMatch?: string;
  idempotent?: boolean | string;
  locale?: string;
  skipAuth?: boolean;
  requestId?: string;
  timeoutMs?: number;
  retries?: number;
}

export interface ApiResponse<T> {
  data: T;
  etag: string | null;
}

type TokenProvider = () => string | null | Promise<string | null>;
type RefreshHandler = () => Promise<string | null>;
type LocaleProvider = () => string;
export type ProblemHandler = (error: ApiError) => void;

let getAccessToken: TokenProvider = () => null;
let refreshAccessToken: RefreshHandler | null = null;
let inFlightRefresh: Promise<string | null> | null = null;
let getActiveLocale: LocaleProvider = () => "ar";
let onProblemHandler: ProblemHandler | null = null;

export function configureApiAuth(
  tokenProvider: TokenProvider,
  onRefresh?: RefreshHandler,
) {
  getAccessToken = tokenProvider;
  refreshAccessToken = onRefresh ?? null;
  inFlightRefresh = null;
}

export function configureApiLocale(localeProvider: LocaleProvider) {
  getActiveLocale = localeProvider;
}

export function configureApiProblemHandler(handler: ProblemHandler | null) {
  onProblemHandler = handler;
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
    return "";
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
  return str ? `?${str}` : "";
}

function generateRequestId(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

function parseRetryAfter(headerValue: string | null): number | undefined {
  if (!headerValue) {
    return undefined;
  }
  const seconds = Number(headerValue);
  if (Number.isFinite(seconds) && seconds >= 0) {
    return Math.ceil(seconds);
  }
  const targetMs = Date.parse(headerValue);
  if (!Number.isNaN(targetMs)) {
    const diffSeconds = Math.ceil((targetMs - Date.now()) / 1000);
    return diffSeconds > 0 ? diffSeconds : 0;
  }
  return undefined;
}

export async function apiUpload(
  path: string,
  file: Blob,
  headers?: HeadersInit,
): Promise<void> {
  const requestHeaders = new Headers(headers);
  requestHeaders.set("X-Request-Id", generateRequestId());
  if (!requestHeaders.has("Content-Type") && file.type) {
    requestHeaders.set("Content-Type", file.type);
  }
  const token = await getAccessToken();
  if (token) {
    requestHeaders.set("Authorization", `Bearer ${token}`);
  }

  const res = await fetchWithTimeout(
    resolveRequestUrl(getApiBaseUrl(), path),
    { method: "PUT", headers: requestHeaders, body: file },
    DEFAULT_TIMEOUT_MS,
  );

  if (!res.ok) {
    const error = new ApiError(res.status, await parseProblem(res), parseRetryAfter(res.headers.get("Retry-After")));
    onProblemHandler?.(error);
    throw error;
  }
}

async function parseProblem(res: Response): Promise<ProblemDetails> {
  const contentType = res.headers.get("content-type") ?? "";
  if (
    contentType.includes("application/json") ||
    contentType.includes("application/problem+json")
  ) {
    try {
      return (await res.json()) as ProblemDetails;
    } catch {
      return { status: res.status, title: res.statusText };
    }
  }
  return { status: res.status, title: res.statusText };
}

const DEFAULT_TIMEOUT_MS = 30_000;
const IDEMPOTENT_METHODS = new Set(["GET", "HEAD"]);
const RETRYABLE_STATUSES = new Set([502, 503, 504]);

function resolveRequestUrl(baseUrl: string, path: string, query?: QueryParams): string {
  const normalizedPath = path.startsWith("/") ? path : `/${path}`;
  const dedupedPath =
    baseUrl.endsWith("/api") && normalizedPath.startsWith("/api/")
      ? normalizedPath.slice(4)
      : normalizedPath;
  return `${baseUrl}${dedupedPath}${serializeQuery(query)}`;
}

async function fetchWithTimeout(
  url: string,
  init: RequestInit,
  timeoutMs: number,
  callerSignal?: AbortSignal | null,
): Promise<Response> {
  if (callerSignal?.aborted) {
    throw callerSignal.reason ?? new DOMException("The operation was aborted.", "AbortError");
  }

  const controller = new AbortController();
  let timedOut = false;

  const onCallerAbort = () => {
    controller.abort(callerSignal?.reason);
  };
  callerSignal?.addEventListener("abort", onCallerAbort, { once: true });

  const timer =
    timeoutMs > 0
      ? setTimeout(() => {
          timedOut = true;
          controller.abort(new DOMException("Request timed out", "TimeoutError"));
        }, timeoutMs)
      : null;

  try {
    return await fetch(url, { ...init, signal: controller.signal });
  } catch (err) {
    if (timedOut) {
      throw new ApiError(408, {
        status: 408,
        title: "Request Timeout",
        detail: `Request timed out after ${timeoutMs}ms`,
      });
    }
    if (err instanceof DOMException && err.name === "AbortError") {
      throw err;
    }
    throw new ApiError(0, {
      status: 0,
      title: "Network Error",
      detail: err instanceof Error ? err.message : "Network request failed",
    });
  } finally {
    if (timer) {
      clearTimeout(timer);
    }
    callerSignal?.removeEventListener("abort", onCallerAbort);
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
    idempotent,
    locale,
    skipAuth = false,
    requestId,
    timeoutMs = DEFAULT_TIMEOUT_MS,
    retries = 0,
    signal: callerSignal,
    headers: customHeaders,
    ...rest
  } = options;

  const resolvedRequestId = requestId ?? generateRequestId();
  const resolvedIdempotencyKey =
    typeof idempotent === "string"
      ? idempotent
      : idempotent === true
        ? generateRequestId()
        : undefined;
  const resolvedLocale = locale ?? getActiveLocale();
  const method = (rest.method ?? "GET").toUpperCase();
  const maxRetries = IDEMPOTENT_METHODS.has(method) ? Math.max(0, retries) : 0;

  const buildHeaders = async (overrideToken?: string | null): Promise<Headers> => {
    const headers = new Headers(customHeaders);
    if (!headers.has("X-Request-Id")) {
      headers.set("X-Request-Id", resolvedRequestId);
    }
    if (!headers.has("Accept-Language") && resolvedLocale) {
      headers.set("Accept-Language", resolvedLocale);
    }
    if (resolvedIdempotencyKey && !headers.has("Idempotency-Key")) {
      headers.set("Idempotency-Key", resolvedIdempotencyKey);
    }
    const isFormData = typeof FormData !== "undefined" && body instanceof FormData;
    if (body !== undefined && !isFormData && !headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }
    if (ifMatch) {
      // HTTP entity tags must be quoted. Callers pass a bare row version in most
      // screens, so add the quotes here and leave already-quoted tags unchanged.
      headers.set("If-Match", /^\d+$/.test(ifMatch) ? `"${ifMatch}"` : ifMatch);
    }
    if (!skipAuth) {
      const token = overrideToken !== undefined ? overrideToken : await getAccessToken();
      if (token) {
        headers.set("Authorization", `Bearer ${token}`);
      }
    }
    return headers;
  };

  const url = resolveRequestUrl(getApiBaseUrl(), path, query);
  const serializedBody =
    body === undefined
      ? undefined
      : typeof FormData !== "undefined" && body instanceof FormData
        ? body
        : JSON.stringify(body);

  let res: Response | null = null;
  let lastError: unknown;

  for (let attempt = 0; attempt <= maxRetries; attempt++) {
    try {
      res = await fetchWithTimeout(
        url,
        {
          ...rest,
          method,
          headers: await buildHeaders(),
          body: serializedBody,
        },
        timeoutMs,
        callerSignal,
      );
      if (attempt < maxRetries && RETRYABLE_STATUSES.has(res.status)) {
        continue;
      }
      break;
    } catch (err) {
      lastError = err;
      if (
        attempt < maxRetries &&
        err instanceof ApiError &&
        (err.isNetworkError || err.isTimeout)
      ) {
        continue;
      }
      throw err;
    }
  }

  if (!res) {
    throw lastError;
  }

  if (res.status === 401 && !skipAuth && refreshAccessToken) {
    const newToken = await runCoordinatedRefresh();
    if (newToken) {
      res = await fetchWithTimeout(
        url,
        {
          ...rest,
          method,
          headers: await buildHeaders(newToken),
          body: serializedBody,
        },
        timeoutMs,
        callerSignal,
      );
    }
  }

  if (!res.ok) {
    const retryAfter = parseRetryAfter(res.headers.get("Retry-After"));
    const error = new ApiError(res.status, await parseProblem(res), retryAfter);
    onProblemHandler?.(error);
    throw error;
  }

  const etag = res.headers.get("ETag");
  if (res.status === 204 || res.headers.get("content-length") === "0") {
    return { data: undefined as T, etag };
  }

  const data = (await res.json()) as T;
  return { data, etag };
}

export async function apiDownloadBlob(
  path: string,
  options?: { query?: QueryParams; accept?: string; signal?: AbortSignal },
): Promise<{ blob: Blob; fileName: string | null }> {
  const token = await getAccessToken();
  const headers = new Headers();
  if (options?.accept) {
    headers.set("Accept", options.accept);
  }
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }
  const url = resolveRequestUrl(getApiBaseUrl(), path, options?.query);
  const res = await fetch(url, {
    method: "GET",
    headers,
    signal: options?.signal,
  });
  if (!res.ok) {
    const retryAfter = parseRetryAfter(res.headers.get("Retry-After"));
    const error = new ApiError(res.status, await parseProblem(res), retryAfter);
    onProblemHandler?.(error);
    throw error;
  }
  const disposition = res.headers.get("Content-Disposition") ?? "";
  const match = /filename\*?=(?:UTF-8''|")?([^";]+)/i.exec(disposition);
  const fileName = match ? decodeURIComponent(match[1].replace(/"/g, "").trim()) : null;
  const blob = await res.blob();
  return { blob, fileName };
}
