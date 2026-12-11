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
import {
  buildPlanModules,
  parseLimitOverrides,
  validateTenantDraft,
  type TenantDraft,
} from "./forms";
import {
  getDaysRemaining,
  getEntitlementStatus,
  getPlanChangeKind,
  getTenantStatus,
} from "./status-maps";

vi.mock("@/i18n/navigation", () => ({
  Link: ({ children, href, ...props }: { children: React.ReactNode; href: string }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  usePathname: () => "/operator/tenants",
  useSearchParams: () => new URLSearchParams(),
}));

vi.mock("next/navigation", async (importOriginal) => {
  const actual = await importOriginal<typeof import("next/navigation")>();
  return { ...actual, useSearchParams: () => new URLSearchParams() };
});

vi.mock("./queries", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./queries")>();
  return {
    ...actual,
    useOperatorSession: vi.fn(),
    useTenants: vi.fn(),
    usePlans: () => ({ data: [] }),
    useCatalog: () => ({ data: undefined }),
  };
});

import { useOperatorSession, useTenants } from "./queries";
import { TenantsConsole } from "./tenants-console";

const validDraft: TenantDraft = {
  code: "nkh-b3",
  nameAr: "النخيل",
  nameEn: "Nakheel",
  adminEmail: "admin@nakheel.test",
  adminFullNameAr: "",
  adminFullNameEn: "",
  planCode: "growth",
  baseCurrency: "EGP",
  timeZone: "Africa/Cairo",
  defaultLocale: "ar",
  countryCode: "EG",
};

describe("operator", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("sends Idempotency-Key through the BFF proxy without a browser Authorization header", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation(
      async () =>
        new Response(JSON.stringify({ tenantId: "t1" }), {
          status: 200,
          headers: { "content-type": "application/json" },
        }),
    );
    vi.stubGlobal("fetch", fetchMock);

    await createTenant(
      {
        code: "nkh",
        nameAr: "النخيل",
        nameEn: "Nakheel",
        planCode: "growth",
        adminEmail: "admin@nakheel.test",
        baseCurrency: "EGP",
        timeZone: "Africa/Cairo",
        defaultLocale: "ar",
        countryCode: "EG",
      },
      "idem-tenant-1",
    );

    const [url1, init1] = fetchMock.mock.calls[0];
    expect(url1).toBe("/api/operator/proxy/tenants");
    const headers = init1?.headers as Record<string, string>;
    expect(headers["Idempotency-Key"]).toBe("idem-tenant-1");
    expect(headers.Authorization).toBeUndefined();

    await changeTenantPlan(
      "t1",
      { targetPlanCode: "starter", reason: "Downgrade" },
      "idem-plan-1",
    );

    const [url2, init2] = fetchMock.mock.calls[1];
    expect(url2).toBe("/api/operator/proxy/tenants/t1/plan");
    expect((init2?.headers as Record<string, string>)["Idempotency-Key"]).toBe("idem-plan-1");
  });

  it("drops idempotency key on 4xx and keeps it on 5xx or network error", () => {
    expect(shouldDropIdempotencyKey(new ApiError(400, { title: "Bad Request", status: 400 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(409, { title: "Conflict", status: 409 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(422, { title: "Unprocessable", status: 422 }))).toBe(true);
    expect(shouldDropIdempotencyKey(new ApiError(500, { title: "Server Error", status: 500 }))).toBe(false);
    expect(shouldDropIdempotencyKey(new ApiError(503, { title: "Unavailable", status: 503 }))).toBe(false);
    expect(shouldDropIdempotencyKey(new ApiError(0, { title: "Network", status: 0 }))).toBe(false);
  });

  it("renders tiles that match the lowercase tenant statuses in the table", () => {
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
          status: "active",
          planCode: "growth",
          entitlementsVersion: 1,
        },
        {
          id: "t2",
          code: "TRL",
          nameAr: "شركة تجريبية",
          nameEn: "Trial Co",
          status: "trial",
          planCode: "starter",
          entitlementsVersion: 1,
        },
        {
          id: "t3",
          code: "SNG",
          nameAr: "شركة ثالثة",
          nameEn: "Third Co",
          status: "active",
          planCode: "growth",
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
    expect(html).not.toContain("0 تجريبية");
  });
});

describe("operator status maps", () => {
  it("maps backend tenant status casing", () => {
    expect(getTenantStatus("active")).toBe("active");
    expect(getTenantStatus("Trial")).toBe("trial");
    expect(getTenantStatus("provisioning")).toBe("provisioning");
    expect(getTenantStatus("whatever")).toBe("unknown");
  });

  it("maps entitlement status casing", () => {
    expect(getEntitlementStatus("Active")).toBe("Active");
    expect(getEntitlementStatus("ReadOnly")).toBe("ReadOnly");
    expect(getEntitlementStatus("NotEnabled")).toBe("NotEnabled");
    expect(getEntitlementStatus("active")).toBe("Unknown");
  });

  it("maps every plan change outcome", () => {
    expect(getPlanChangeKind("Applied")).toBe("Applied");
    expect(getPlanChangeKind("PendingConfirmation")).toBe("PendingConfirmation");
    expect(getPlanChangeKind("UsageVerificationUnavailable")).toBe("UsageVerificationUnavailable");
    expect(getPlanChangeKind("ExceedsUsage")).toBe("ExceedsUsage");
  });

  it("counts days left only when an end date is known", () => {
    expect(getDaysRemaining(null)).toBeUndefined();
    const inSixDays = new Date(Date.now() + 6 * 86_400_000).toISOString();
    expect(getDaysRemaining(inSixDays)).toBe(6);
  });
});

describe("operator forms", () => {
  it("accepts a valid company and a plan available for new subscriptions", () => {
    expect(validateTenantDraft(validDraft)).toEqual({});
  });

  it("rejects an uppercase code, a missing name, and a bad email", () => {
    const errors = validateTenantDraft({
      ...validDraft,
      code: "NKH",
      nameAr: "",
      nameEn: "",
      adminEmail: "bad",
    });
    expect(errors.code).toBe("invalid");
    expect(errors.nameAr).toBe("nameRequired");
    expect(errors.adminEmail).toBe("invalid");
  });

  it("builds plan modules and skips excluded modules", () => {
    const modules = buildPlanModules([
      { moduleCode: "cost", included: true },
      { moduleCode: "site", included: false },
      { moduleCode: "procurement", included: true },
    ]);
    expect(modules).toEqual([
      { moduleCode: "cost", included: true },
      { moduleCode: "procurement", included: true },
    ]);
  });

  it("rejects malformed limits", () => {
    expect(parseLimitOverrides("users=30")).toEqual({ users: 30 });
    expect(parseLimitOverrides("users=")).toBeNull();
    expect(parseLimitOverrides("users")).toBeNull();
    expect(parseLimitOverrides("")).toBeNull();
  });
});
