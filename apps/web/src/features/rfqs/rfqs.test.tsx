import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import { ApiError } from "@/lib/api/client";
import type { QuoteComparisonResult, RfqDetails } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  detail: undefined as RfqDetails | undefined,
  detailError: null as unknown,
  detailLoading: false,
  comparison: undefined as QuoteComparisonResult | undefined,
}));

vi.mock("./queries", () => ({
  useRfq: () => ({
    data: mockState.detailError ? undefined : mockState.detail,
    isLoading: mockState.detailLoading,
    isError: Boolean(mockState.detailError),
    error: mockState.detailError,
    refetch: vi.fn(),
  }),
  useRfqComparison: () => ({
    data: mockState.comparison,
    isLoading: false,
    isError: false,
  }),
  useSendRfq: () => ({ mutate: vi.fn(), isPending: false }),
  useCloseRfq: () => ({ mutate: vi.fn(), isPending: false }),
  useCancelRfq: () => ({ mutate: vi.fn(), isPending: false }),
  useExtendRfqDeadline: () => ({ mutate: vi.fn(), isPending: false }),
  useReopenRfq: () => ({ mutate: vi.fn(), isPending: false }),
  useAddRfqInvitation: () => ({ mutate: vi.fn(), isPending: false }),
  useCaptureRfqQuote: () => ({ mutate: vi.fn(), isPending: false }),
  useReviseRfqQuote: () => ({ mutate: vi.fn(), isPending: false }),
  useFreezeRfqComparison: () => ({ mutate: vi.fn(), isPending: false }),
  useAwardRfq: () => ({ mutate: vi.fn(), isPending: false }),
}));

vi.mock("@/features/suppliers/api", () => ({
  listSuppliers: vi.fn(async () => [
    {
      partyId: "sup-1",
      partyNo: "SUP-001",
      nameAr: "شركة الحديد",
      nameEn: "Steel Co",
      partyStatus: "active",
      status: "approved",
    },
  ]),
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

import { RfqDetail } from "./components/rfq-detail";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "en") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider
        locale={locale}
        messages={locale === "ar" ? arMessages : enMessages}
      >
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

const sampleRfq: RfqDetails = {
  id: "rfq-1",
  rfqNumber: "RFQ-2026-001",
  projectId: "proj-1",
  title: "Structural Steel Supply",
  status: "closed",
  deadlineAt: "2026-12-20T12:00:00Z",
  needByDate: "2026-12-25",
  instructions: "Deliver to Gate B",
  sentAt: "2026-12-16T10:00:00Z",
  closedAt: "2026-12-16T15:00:00Z",
  awardedAt: null,
  awardedBy: null,
  awardReason: null,
  awardOverrideReason: null,
  rowVersion: 2,
  lines: [
    {
      id: "line-1",
      purchaseRequestLineId: "req-line-1",
      workPackageId: "wp-1",
      costCodeId: "cc-1",
      materialId: null,
      description: "Rebar 16mm",
      quantity: 20,
      unitCode: "TON",
    },
  ],
  invitations: [
    {
      supplierId: "sup-1",
      channel: "email",
      status: "quoted",
      viewedAt: null,
      respondedAt: "2026-12-16T12:00:00Z",
    },
  ],
  quotes: [
    {
      id: "q-1",
      supplierId: "sup-1",
      quoteNumber: "QT-001",
      supplierQuoteReference: "EXT-99",
      revisionNo: 1,
      supersedesId: null,
      isCurrent: true,
      status: "received",
      channel: "email",
      currency: "SAR",
      fxRate: 1,
      receivedOn: "2026-12-16",
      validUntil: "2027-01-15",
      creditDays: 30,
      advancePct: 10,
      isLate: false,
      lines: [],
    },
  ],
  comparison: [
    {
      quoteId: "q-1",
      rowNo: 1,
      landedAmount: 50000,
      creditValueAmount: 0,
      advanceCostAmount: 0,
      effectiveAmount: 50000,
      leadTimeDays: 7,
      reliabilityScore: 95,
      costScore: 100,
      leadTimeScore: 90,
      totalScore: 96,
      rank: 1,
      exclusionReason: null,
      priceAboveRecent: false,
    },
  ],
  purchaseOrderId: "po-123",
  sourcePurchaseRequestId: "req-1",
};

describe("RfqDetail", () => {
  it("renders RFQ details, comparison, and linked PO", () => {
    mockState.detailError = null;
    mockState.detailLoading = false;
    mockState.detail = sampleRfq;
    mockState.permissions = [
      PERMISSIONS.PROCUREMENT_RFQ_VIEW,
      PERMISSIONS.PROCUREMENT_RFQ_AWARD,
      PERMISSIONS.PROCUREMENT_PRICE_VIEW,
    ];

    const html = renderApp(<RfqDetail rfqId="rfq-1" />);
    expect(html).toContain("RFQ-2026-001");
    expect(html).toContain("Structural Steel Supply");
    expect(html).toContain("Rebar 16mm");
    expect(html).toContain("QT-001");
    expect(html).toContain("/procurement/purchase-orders/po-123");
    expect(html).toContain("Award &amp; create PO");
  });

  it("hides award controls without award permission", () => {
    mockState.detailError = null;
    mockState.detail = sampleRfq;
    mockState.permissions = [PERMISSIONS.PROCUREMENT_RFQ_VIEW];

    const html = renderApp(<RfqDetail rfqId="rfq-1" />);
    expect(html).not.toContain("Award &amp; create PO");
  });

  it("renders Arabic labels", () => {
    mockState.detailError = null;
    mockState.detail = sampleRfq;
    mockState.permissions = [PERMISSIONS.PROCUREMENT_RFQ_VIEW];

    const html = renderApp(<RfqDetail rfqId="rfq-1" />, "ar");
    expect(html).toContain("مقارنة العروض");
    expect(html).toContain("مغلق");
  });

  it("renders error state when RFQ fails to load", () => {
    mockState.detail = undefined;
    mockState.detailError = new ApiError(404, { detail: "not found" });

    const html = renderApp(<RfqDetail rfqId="rfq-404" />);
    expect(html).toContain("Unable to load RFQs");
  });
});
