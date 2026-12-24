import type { paths } from "@contracts/openapi/v1";
import {
  apiRequest,
  type ApiRequestOptions,
  type ApiResponse,
  type QueryParams,
} from "./client";

export type OpenApiPaths = paths;
export type HttpMethod = "get" | "post" | "put" | "patch" | "delete";

export type AllowedHttpMethod<P extends keyof OpenApiPaths> = {
  [M in HttpMethod]: OpenApiPaths[P][M] extends Record<string, unknown> ? M : never;
}[HttpMethod];

type OperationFor<P extends keyof OpenApiPaths, M extends HttpMethod> =
  OpenApiPaths[P][M] extends Record<string, unknown> ? OpenApiPaths[P][M] : never;

export type PathParams<P extends keyof OpenApiPaths, M extends HttpMethod> =
  OperationFor<P, M> extends { parameters: { path: infer PP } } ? PP : never;

export type QueryParamsFor<P extends keyof OpenApiPaths, M extends HttpMethod> =
  OperationFor<P, M> extends { parameters: { query?: infer Q } } ? Q : never;

export type RequestBodyFor<P extends keyof OpenApiPaths, M extends HttpMethod> =
  OperationFor<P, M> extends { requestBody: { content: { "application/json": infer B } } }
    ? B
    : OperationFor<P, M> extends { requestBody?: { content: { "application/json": infer B } } }
      ? B | undefined
      : never;

type SuccessStatus = 200 | 201 | 202 | 204;

type ResponseContent<R> = R extends { content: { "application/json": infer T } }
  ? T
  : R extends { content?: never }
    ? void
    : void;

export type ResponseFor<P extends keyof OpenApiPaths, M extends HttpMethod> =
  OperationFor<P, M> extends { responses: infer Responses }
    ? {
        [S in SuccessStatus & keyof Responses]: ResponseContent<Responses[S]>;
      }[SuccessStatus & keyof Responses]
    : void;

type BaseOptions = Omit<ApiRequestOptions, "method" | "body" | "query">;

export type OpenApiRequestOptions<
  P extends keyof OpenApiPaths,
  M extends HttpMethod,
> = BaseOptions &
  ([PathParams<P, M>] extends [never] ? object : { pathParams: PathParams<P, M> }) &
  ([QueryParamsFor<P, M>] extends [never]
    ? object
    : { query?: QueryParamsFor<P, M> }) &
  ([RequestBodyFor<P, M>] extends [never]
    ? object
    : undefined extends RequestBodyFor<P, M>
      ? { body?: Exclude<RequestBodyFor<P, M>, undefined> }
      : { body: RequestBodyFor<P, M> });

function interpolatePath(
  template: string,
  pathParams?: Record<string, string | number | boolean>,
): string {
  if (!pathParams) {
    return template;
  }
  return template.replace(/\{([^}]+)\}/g, (_, key: string) => {
    const value = pathParams[key];
    if (value === undefined) {
      throw new Error(`Missing required path parameter "${key}" for "${template}".`);
    }
    return encodeURIComponent(String(value));
  });
}

/**
 * Typed OpenAPI request helper backed by `contracts/openapi/v1.d.ts`.
 * Enforces path, method, path/query params, request body, and response types at compile time.
 */
export function openapiRequest<
  P extends keyof OpenApiPaths,
  M extends AllowedHttpMethod<P>,
>(
  path: P,
  method: M,
  ...args: [OpenApiRequestOptions<P, M>] extends [BaseOptions]
    ? [options?: OpenApiRequestOptions<P, M>]
    : [options: OpenApiRequestOptions<P, M>]
): Promise<ApiResponse<ResponseFor<P, M>>> {
  const options = (args[0] ?? {}) as BaseOptions & {
    pathParams?: Record<string, string | number | boolean>;
    query?: QueryParams;
    body?: unknown;
  };

  const { pathParams, query, body, ...rest } = options;
  const resolvedPath = interpolatePath(String(path), pathParams);

  return apiRequest<ResponseFor<P, M>>(resolvedPath, {
    ...rest,
    method: method.toUpperCase(),
    query,
    body,
  });
}
