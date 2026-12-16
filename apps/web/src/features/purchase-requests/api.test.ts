import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { installFetchMock } from "@/lib/test-utils/fetch-mock";
import {
  createPurchaseRequest,
  getPurchaseRequest,
  submitPurchaseRequest,
} from "./api";

describe("purchase request api", () => {
  let fetchMock: ReturnType<typeof installFetchMock>["fetchMock"];
  let restore: () => void;

  beforeEach(() => {
    ({ fetchMock, restore } = installFetchMock());
  });

  afterEach(() => {
    restore();
  });

  it("creates a request with POST /api/v1/procurement/purchase-requests", async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ id: "purchase-request-1", status: "draft" }), {
        status: 201,
        headers: { "content-type": "application/json" },
      }),
    );

    const result = await createPurchaseRequest({
      projectId: "proj-1",
      currency: "SAR",
      priority: "normal",
      notes: null,
      lines: [
        {
          workPackageId: "wp-1",
          costCodeId: "cc-1",
          materialId: null,
          itemDescription: "Cement bags",
          quantity: 10,
          unitCode: "bag",
          neededByDate: "2026-12-20",
          estimatedUnitPrice: 55,
          zoneId: null,
        },
      ],
    });

    expect(result.id).toBe("purchase-request-1");
    const [url, init] = fetchMock.mock.calls[0];
    expect(String(url)).toContain("/api/v1/procurement/purchase-requests");
    expect(init?.method).toBe("POST");
    const body = JSON.parse(String(init?.body));
    expect(body.lines[0].itemDescription).toBe("Cement bags");
  });

  it("reads a request by id", async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ id: "purchase-request-1", status: "draft", lines: [] }), {
        status: 200,
        headers: { "content-type": "application/json" },
      }),
    );

    const result = await getPurchaseRequest("purchase-request-1");
    expect(result.status).toBe("draft");
    expect(String(fetchMock.mock.calls[0][0])).toContain(
      "/api/v1/procurement/purchase-requests/purchase-request-1",
    );
  });

  it("submits a request with POST /{id}/submit", async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ id: "purchase-request-1", status: "submitted" }), {
        status: 200,
        headers: { "content-type": "application/json" },
      }),
    );

    const result = await submitPurchaseRequest("purchase-request-1");
    expect(result.status).toBe("submitted");
    const [url, init] = fetchMock.mock.calls[0];
    expect(String(url)).toContain("/api/v1/procurement/purchase-requests/purchase-request-1/submit");
    expect(init?.method).toBe("POST");
  });
});
