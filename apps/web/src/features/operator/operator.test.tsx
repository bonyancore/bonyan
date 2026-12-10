import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { afterEach, describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import { ToastProvider } from "@/components/ui/toast";
import { ApiError } from "@/lib/api/client";
import { changeTenantPlan, createTenant } from "./api";
import { shouldDropIdempotencyKey } from "./queries";

vi.mock("./queries", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./queries")>();
  return {
    ...actual,
    useOperatorSession: vi.fn(),
    useTenants: vi.fn(),
    usePlans: () => ({ data: [] }),
    useCreateTenant: () => ({ mutateAsync: vi.fn(), isPending: false, resetIdempotencyKey: vi.fn() }),
    useRetryProvisioning: () => ({ mutate: vi.fn(), isPending: false }),
    useChangeTenantPlan: () => ({ mutateAsync: vi.fn(), isPending: false }),
    useConfirmPlanDowngrade: () => ({ mutateAsync: vi.fn(), isPending: false }),
    useGrantEntitlement: () => ({ mutateAsync: vi.fn(), isPending: false }),
    useTenantDetail: () => ({ data: undefined, isLoading: false }),
  };
});

import { useOperatorSession, useTenants } from "./queries";
import { TenantsConsole } from "./tenants-console";

describe("operator", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("sends Idempotency-Key and uses BFF proxy without browser Authorization header", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation(
      async () =>
        new Response(JSON.stringify({ id: "t1" }), {
          status: 200,
          headers: { "content-type": "application/json" },
        }),
    );
    vi.stubGlobal("fetch", fetchMock);

    await createTenant(
      {
        code: "NKH",
        nameAr: "النخيل",
        nameEn: "Nakheel",
        planCode: "growth",
        adminEmail: "admin@nakheel.test",
        baseCurrency: "SAR",
        timeZone: "Asia/Riyadh",
        defaultLocale: "ar",
        countryCode: "SA",
      },
      "idem-tenant-1",
    );

    const [url1, init1] = fetchMock.mock.calls[0];
    expect(url1).toBe("/api/operator/proxy/tenants");
    const h1 = init1?.headers as Record<string, string>;
    expect(h1["Idempotency-Key"]).toBe("idem-tenant-1");
    expect(h1.Authorization).toBeUndefined();

    await changeTenantPlan(
      "t1",
      { targetPlanCode: "starter", reason: "Downgrade" },
      "idem-plan-1",
    );

    const [url2, init2] = fetchMock.mock.calls[1];
    expect(url2).toBe("/api/operator/proxy/tenants/t1/plan");
    const h2 = init2?.headers as Record<string, string>;
    expect(h2["Idempotency-Key"]).toBe("idem-plan-1");
  });

  it("drops idempotency key on 4xx and keeps it on 5xx or network error", () => {
    expect(shouldDropIdempotencyKey(new ApiError(400, { title: "Bad Request", status: 400 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(409, { title: "Conflict", status: 409 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(422, { title: "Unprocessable", status: 422 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(500, { title: "Server Error", status: 500 }))).toBe(false);
    expect(shouldDropIdempotencyKey(new ApiError(503, { title: "Unavailable", status: 503 }))).toBe(false);
    expect(shouldDropIdempotencyKey(new ApiError(0, { title: "Network", status: 0 }))).toBe(false);
  });

  it("renders real tenant tiles and hides create button for read-only operator_support", () => {
    vi.mocked(useOperatorSession).mockReturnValue({
      data: {
        operatorId: "op1",
        email: "support@bonyan.test",
        roles: ["operator_support"],
        permissions: ["operator.tenant.read"],
        expiresAt: Date.now() + 600_000,
      },
    } as unknown as ReturnType<typeof useOperatorSession>);

    vi.mocked(useTenants).mockReturnValue({
      data: [
        {
          id: "t1",
          code: "NKH",
          nameAr: "شركة النخيل",
          nameEn: "Nakheel Co",
          status: "Active",
          planCode: "growth",
          entitlementsVersion: 1,
        },
        {
          id: "t2",
          code: "TRL",
          nameAr: "شركة تجريبية",
          nameEn: "Trial Co",
          status: "Trial",
          planCode: "starter",
          entitlementsVersion: 1,
        },
      ],
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useTenants>);

    const qc = new QueryClient();
    const html = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="ar" messages={arMessages}>
          <ToastProvider>
            <TenantsConsole />
          </ToastProvider>
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );

    expect(html).toContain("الشركات المشتركة");
    expect(html).toContain("شركة النخيل");
    expect(html).toContain("1 تجريبية");
    expect(html).not.toContain("شركة جديدة");
  });
});
