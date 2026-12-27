import { NextResponse } from "next/server";

/**
 * Preserves a backend 429 response exactly enough for the client to see the
 * rate-limit contract: status, Retry-After, Content-Type, and body.
 * Other upstream errors keep the existing JSON response behavior.
 */
export function buildUpstreamErrorResponse(
  upstream: Response,
  text: string,
  data: Record<string, unknown>,
): NextResponse {
  if (upstream.status === 429) {
    const headers = new Headers();
    const contentType = upstream.headers.get("content-type");
    if (contentType) {
      headers.set("content-type", contentType);
    }
    const retryAfter = upstream.headers.get("retry-after");
    if (retryAfter) {
      headers.set("retry-after", retryAfter);
    }
    return new NextResponse(text, { status: 429, headers });
  }

  return NextResponse.json(data, { status: upstream.status });
}
