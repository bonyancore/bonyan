import { NextRequest, NextResponse } from "next/server";
import { getApiBaseUrl } from "@/lib/api/config";
import { buildForwardedHeaders } from "@/lib/security/bff-cookies";
import { assertSameOrigin } from "@/lib/security/bff-origin";
import {
  deleteOperatorCookies,
  readOperatorToken,
} from "@/lib/security/operator-cookies";

const ALLOWED_PREFIXES = new Set(["tenants", "plans", "catalog"]);

function isSafeProxyPath(path: string[] | undefined): path is string[] {
  if (!path || path.length === 0 || !ALLOWED_PREFIXES.has(path[0])) {
    return false;
  }
  return path.every((segment) => {
    if (!segment || segment === "." || segment === ".." || /%2e/i.test(segment)) {
      return false;
    }
    try {
      const decoded = decodeURIComponent(segment);
      if (
        !decoded ||
        decoded === "." ||
        decoded === ".." ||
        decoded.includes("/") ||
        decoded.includes("\\")
      ) {
        return false;
      }
    } catch {
      return false;
    }
    return true;
  });
}

async function handleProxy(
  req: NextRequest,
  context: { params: Promise<{ path: string[] }> },
) {
  const method = req.method.toUpperCase();
  if (method !== "GET" && method !== "HEAD") {
    const originError = assertSameOrigin(req);
    if (originError) return originError;
  }

  const { path } = await context.params;
  if (!isSafeProxyPath(path)) {
    return NextResponse.json({ title: "Not found", status: 404 }, { status: 404 });
  }

  const token = readOperatorToken(req);
  if (!token) {
    const res = NextResponse.json(
      { code: "operator_session_expired", status: 401 },
      { status: 401 },
    );
    deleteOperatorCookies(res, req);
    return res;
  }

  const targetUrl = `${getApiBaseUrl()}/operator/v1/${path.join("/")}${req.nextUrl.search}`;
  const headers: Record<string, string> = {
    Authorization: `Bearer ${token}`,
    Accept: "application/json",
    ...buildForwardedHeaders(req),
  };

  for (const h of [
    "content-type",
    "idempotency-key",
    "x-request-id",
    "if-match",
    "accept-language",
  ]) {
    const val = req.headers.get(h);
    if (val) {
      headers[h] = val;
    }
  }

  const body =
    method !== "GET" && method !== "HEAD" ? await req.text() : undefined;

  let upstream: Response;
  try {
    upstream = await fetch(targetUrl, {
      method,
      headers,
      body: body && body.length > 0 ? body : undefined,
    });
  } catch {
    return NextResponse.json(
      { title: "Operator API unavailable", status: 503 },
      { status: 503 },
    );
  }

  if (upstream.status === 401) {
    const res = NextResponse.json(
      { code: "operator_session_expired", status: 401 },
      { status: 401 },
    );
    deleteOperatorCookies(res, req);
    return res;
  }

  const outHeaders = new Headers();
  for (const h of ["content-type", "etag", "retry-after", "idempotent-replay"]) {
    const val = upstream.headers.get(h);
    if (val) outHeaders.set(h, val);
  }

  if (upstream.status === 204) {
    return new NextResponse(null, { status: 204, headers: outHeaders });
  }

  const text = await upstream.text();
  return new NextResponse(text, {
    status: upstream.status,
    headers: outHeaders,
  });
}

export const GET = handleProxy;
export const POST = handleProxy;
export const PUT = handleProxy;
export const PATCH = handleProxy;
export const DELETE = handleProxy;
