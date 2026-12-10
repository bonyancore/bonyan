import { vi } from "vitest";

export function jsonResponse(
  body: unknown,
  init: { status?: number; headers?: Record<string, string> } = {},
): Response {
  return new Response(JSON.stringify(body), {
    status: init.status ?? 200,
    headers: {
      "content-type": "application/json",
      ...init.headers,
    },
  });
}

export function problemResponse(
  status: number,
  problem: {
    code?: string;
    title?: string;
    detail?: string;
    errors?: Record<string, string[]>;
  },
  headers: Record<string, string> = {},
): Response {
  return new Response(
    JSON.stringify({
      status,
      ...problem,
    }),
    {
      status,
      headers: {
        "content-type": "application/problem+json",
        ...headers,
      },
    },
  );
}

export function installFetchMock() {
  const fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  return {
    fetchMock,
    restore: () => {
      vi.unstubAllGlobals();
      fetchMock.mockReset();
    },
  };
}
