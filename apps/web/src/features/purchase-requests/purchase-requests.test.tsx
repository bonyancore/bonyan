import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { ApiError } from "@/lib/api/client";
import type { PurchaseRequestDetails } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  detail: undefined as PurchaseRequestDetails | undefined,
  detailError: null as unknown,
  detailLoading: false,
}));

vi.mock("./queries", () => ({
  usePurchaseRequest: () => ({
    data: mockState.detailError ? undefined : mockState.detail,
    isLoading: mockState.detailLoading,
    isError: Boolean(mockState.detailError),
    error: mockState.detailError,
    refetch: vi.fn(),
  }),
  useSubmitPurchaseRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useCancelPurchaseRequest: () => ({ mutate: vi.fn(), isPending: false }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: {
      id: "u1",
      tenantId: "t1",
      numerals: "western",
      locale: "en",
      permissions: mockState.permissions,
    },
    can: (permission: string) => mockState.permissions.includes(permission),
  }),
}));

import { PurchaseRequestDetail } from "./components/purchase-request-detail";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "en") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider locale={locale} messages={locale === "ar" ? arMessages : enMessages}>
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

const request = (overrides: Partial<PurchaseRequestDetails> = {}): PurchaseRequestDetails => ({
  id: "purchase-request-1",
  prNumber: "PR-0087",
  projectId: "proj-1",
  siteRequestId: null,
  status: "draft",
  requestedBy: "u1",
  priority: "urgent",
  notes: "Site delivery before noon",
  currency: "SAR",
  estimatedAmount: 550,
  approvalInstanceId: null,
  budgetStatus: "within_budget",
  rejectionReason: null,
  rowVersion: 2,
  lines: [
    {
      id: "l1",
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
  ...overrides,
});

describe("Purchase Request detail", () => {
  it("renders the request with lines and estimated total", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detailError = null;
    mockState.detailLoading = false;
    mockState.detail = request();

    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(html).toContain("PR-0087");
    expect(html).toContain("Draft");
    expect(html).toContain("Urgent");
    expect(html).toContain("Cement bags");
    expect(html).toContain("550");
  });

  it("offers submit only for drafts to users with create permission", () => {
    mockState.permissions = [
      "procurement.purchase_request.view",
      "procurement.purchase_request.create",
    ];
    mockState.detail = request({ status: "draft" });
    const draftHtml = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(draftHtml).toContain("Submit for approval");

    mockState.detail = request({ status: "submitted" });
    const submittedHtml = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(submittedHtml).not.toContain("Submit for approval");
  });

  it("hides submit without create permission", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detail = request({ status: "draft" });
    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(html).not.toContain("Submit for approval");
  });

  it("links to the approval instance when one exists", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detail = request({ status: "submitted", approvalInstanceId: "ap-1" });
    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(html).toContain("/system/approvals/instances/ap-1");
  });

  it("marks pricing as hidden when the backend withholds prices", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detail = request({
      estimatedAmount: null,
      lines: [
        {
          id: "l1",
          workPackageId: "wp-1",
          costCodeId: "cc-1",
          materialId: null,
          itemDescription: "Cement bags",
          quantity: 10,
          unitCode: "bag",
          neededByDate: "2026-12-20",
          estimatedUnitPrice: null,
          zoneId: null,
        },
      ],
    });
    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "en");
    expect(html).toContain("Pricing not available");
  });

  it("renders an error state when loading fails", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detail = undefined;
    mockState.detailError = new ApiError(404, { title: "Not found", status: 404 });
    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-404" />, "en");
    expect(html).toContain("Purchase request not found");
  });

  it("renders Arabic labels", () => {
    mockState.permissions = ["procurement.purchase_request.view"];
    mockState.detailError = null;
    mockState.detail = request();
    const html = renderApp(<PurchaseRequestDetail requestId="purchase-request-1" />, "ar");
    expect(html).toContain("PR-0087");
    expect(html).toContain("مسودة");
  });
});
