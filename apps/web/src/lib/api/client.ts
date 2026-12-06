import { getApiBaseUrl } from "./config";

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errors?: Record<string, string[]>;
}

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Request failed with status ${status}`);
    this.name = "ApiError";
    this.status = status;
    this.problem = problem;
  }
}

export type QueryParamPrimitive = string | number | boolean | null | undefined;
export type QueryParams = Record<string, QueryParamPrimitive | QueryParamPrimitive[]>;

export interface ApiRequestOptions extends Omit<RequestInit, "body"> {
  body?: unknown;
  query?: QueryParams;
  ifMatch?: string;
  skipAuth?: boolean;
  requestId?: string;
}

export interface ApiResponse<T> {
  data: T;
  etag: string | null;
}

type TokenProvider = () => string | null | Promise<string | null>;
type RefreshHandler = () => Promise<string | null>;

let getAccessToken: TokenProvider = () => null;
let refreshAccessToken: RefreshHandler | null = null;
let inFlightRefresh: Promise<string | null> | null = null;

export function configureApiAuth(
  tokenProvider: TokenProvider,
  onRefresh?: RefreshHandler,
) {
  getAccessToken = tokenProvider;
  refreshAccessToken = onRefresh ?? null;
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

export async function apiRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<ApiResponse<T>> {
  const {
    body,
    query,
    ifMatch,
    skipAuth = false,
    requestId,
    headers: customHeaders,
    ...rest
  } = options;

  const resolvedRequestId = requestId ?? generateRequestId();

  const buildHeaders = async (overrideToken?: string | null): Promise<Headers> => {
    const headers = new Headers(customHeaders);
    if (!headers.has("X-Request-Id")) {
      headers.set("X-Request-Id", resolvedRequestId);
    }
    if (body !== undefined && !headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }
    if (ifMatch) {
      headers.set("If-Match", ifMatch);
    }
    if (!skipAuth) {
      const token = overrideToken !== undefined ? overrideToken : await getAccessToken();
      if (token) {
        headers.set("Authorization", `Bearer ${token}`);
      }
    }
    return headers;
  };

  const normalizedPath = path.startsWith("/") ? path : `/${path}`;
  const url = `${getApiBaseUrl()}${normalizedPath}${serializeQuery(query)}`;
  const serializedBody = body !== undefined ? JSON.stringify(body) : undefined;

  let res = await fetch(url, {
    ...rest,
    headers: await buildHeaders(),
    body: serializedBody,
  });

  if (res.status === 401 && !skipAuth && refreshAccessToken) {
    const newToken = await runCoordinatedRefresh();
    if (newToken) {
      res = await fetch(url, {
        ...rest,
        headers: await buildHeaders(newToken),
        body: serializedBody,
      });
    }
  }

  if (!res.ok) {
    throw new ApiError(res.status, await parseProblem(res));
  }

  const etag = res.headers.get("ETag");
  if (res.status === 204 || res.headers.get("content-length") === "0") {
    return { data: undefined as T, etag };
  }

  const data = (await res.json()) as T;
  return { data, etag };
}
