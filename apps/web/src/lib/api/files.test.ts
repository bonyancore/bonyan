import { describe, expect, it, vi } from "vitest";
import { getFileDownloadUrl } from "./files";
import * as openapi from "./openapi";

describe("getFileDownloadUrl", () => {
  it("calls POST /api/v1/platform/files/{id}/download", async () => {
    const mockResponse = {
      url: "https://example.com/signed-file",
      expiresAt: "2026-12-24T20:00:00Z",
      fileName: "report.pdf",
    };
    const spy = vi.spyOn(openapi, "openapiRequest").mockResolvedValueOnce({
      data: mockResponse,
      status: 200,
      headers: new Headers(),
      etag: null,
    });

    const result = await getFileDownloadUrl("file-123");

    expect(spy).toHaveBeenCalledWith(
      "/api/v1/platform/files/{id}/download",
      "post",
      { pathParams: { id: "file-123" } },
    );
    expect(result).toEqual(mockResponse);
    spy.mockRestore();
  });
});
