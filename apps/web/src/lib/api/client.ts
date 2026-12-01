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

export interface ApiRequestOptions extends Omit<RequestInit, "body"> {
  body?: unknown;
  ifMatch?: string;
  skipAuth?: boolean;
}

export interface ApiResponse<T> {
  data: T;
  etag: string | null;
}

type TokenProvider = () => string | null | Promise<string | null>;
type RefreshHandler = () => Promise<string | null>;

let getAccessToken: TokenProvider = () => null;
let refreshAccessToken: RefreshHandler | null = null;

export function configureApiAuth(
  tokenProvider: TokenProvider,
  onRefresh?: RefreshHandler,
) {
  getAccessToken = tokenProvider;
  refreshAccessToken = onRefresh ?? null;
}

function getBaseUrl(): string {
  return (process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5000").replace(/\/+$/, "");
}

async function parseProblem(res: Response): Promise<ProblemDetails> {
  const contentType = res.headers.get("content-type") ?? "";
  if (contentType.includes("application/json") || contentType.includes("application/problem+json")) {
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
  const { body, ifMatch, skipAuth = false, headers: customHeaders, ...rest } = options;

  const buildHeaders = async (overrideToken?: string | null): Promise<Headers> => {
    const headers = new Headers(customHeaders);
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

  const url = `${getBaseUrl()}${path.startsWith("/") ? path : `/${path}`}`;
  const serializedBody = body !== undefined ? JSON.stringify(body) : undefined;

  let res = await fetch(url, {
    ...rest,
    headers: await buildHeaders(),
    body: serializedBody,
  });

  if (res.status === 401 && !skipAuth && refreshAccessToken) {
    const newToken = await refreshAccessToken();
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
  if (res.status === 204) {
    return { data: undefined as T, etag };
  }

  const data = (await res.json()) as T;
  return { data, etag };
}
