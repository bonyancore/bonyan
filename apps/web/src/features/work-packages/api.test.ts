import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { configureApiAuth } from "@/lib/api/client";
import { listAllWorkPackages } from "./api";

describe("listAllWorkPackages", () => {
  const fetchMock = vi.fn<typeof fetch>();

  beforeEach(() => {
    vi.stubGlobal("fetch", fetchMock);
    configureApiAuth(() => "test-token");
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    fetchMock.mockReset();
    configureApiAuth(() => null);
  });

  it("follows nextCursor until the last page and returns every work package", async () => {
    const workPackage = (id: string) => ({
      id,
      code: id,
      nameAr: "حزمة",
      nameEn: `Package ${id}`,
      tradeId: "trade-1",
      status: "active",
      projectId: "project-1",
      rowVersion: 1,
    });

    fetchMock
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            items: [workPackage("wp-1")],
            nextCursor: "cursor-page-2",
          }),
          { status: 200, headers: { "content-type": "application/json" } },
        ),
      )
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            items: [workPackage("wp-2")],
            nextCursor: null,
          }),
          { status: 200, headers: { "content-type": "application/json" } },
        ),
      );

    const items = await listAllWorkPackages({ projectId: "project-1", limit: 200 });

    expect(items.map((item) => item.id)).toEqual(["wp-1", "wp-2"]);
    expect(fetchMock).toHaveBeenCalledTimes(2);

    const firstUrl = String(fetchMock.mock.calls[0][0]);
    const secondUrl = String(fetchMock.mock.calls[1][0]);
    expect(firstUrl).toContain("/api/v1/core/work-packages?");
    expect(firstUrl).toContain("projectId=project-1");
    expect(firstUrl).toContain("limit=200");
    expect(firstUrl).not.toContain("cursor=");
    expect(secondUrl).toContain("cursor=cursor-page-2");
  });
});
