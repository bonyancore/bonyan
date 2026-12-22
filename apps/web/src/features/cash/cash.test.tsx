import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import type { CashForecast, Payable, Receivable, ReceivableReceipt } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  forecast: undefined as CashForecast | undefined,
  payables: [] as Payable[],
  receivables: [] as Receivable[],
  receipts: [] as ReceivableReceipt[],
}));

vi.mock("./queries", () => ({
  useCashForecast: () => ({
    data: mockState.forecast,
    isLoading: false,
    isError: false,
    error: null,
  }),
  usePayables: () => ({
    data: mockState.payables,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useReceivables: () => ({
    data: mockState.receivables,
    isLoading: false,
    isError: false,
    error: null,
  }),
  usePayableHistory: () => ({
    data: [],
    isLoading: false,
  }),
  useReceivableHistory: () => ({
    data: mockState.receipts,
    isLoading: false,
  }),
  useMarkPayablePaid: () => ({ mutate: vi.fn(), isPending: false }),
  useMarkReceivableReceived: () => ({ mutate: vi.fn(), isPending: false }),
}));

vi.mock("@/features/authorization", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/features/authorization")>();
  return {
    ...actual,
    useCan: (permission: string) => mockState.permissions.includes(permission),
  };
});

vi.mock("@/features/authorization/hooks/use-can", () => ({
  useCan: (permission: string) => mockState.permissions.includes(permission),
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "proj-1",
    activeProject: { id: "proj-1", contractCurrency: "SAR" },
  }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
  usePathname: () => "/cash/forecast",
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

import { CashForecastView } from "./components/cash-forecast-view";
import { PayablesView } from "./components/payables-view";
import { ReceivablesView } from "./components/receivables-view";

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

const sampleForecast: CashForecast = {
  projectId: "proj-1",
  startWeek: "2026-12-14",
  weeks: 13,
  lowestBalance: -5000,
  deficitWeeks: 1,
  generatedAt: "2026-12-16T12:00:00Z",
  positions: [
    {
      weekNumber: 1,
      weekStarting: "2026-12-14",
      openingBalance: 10000,
      expectedInflows: 0,
      expectedOutflows: 15000,
      closingBalance: -5000,
      shortfallProbability: 0.8,
      isShortfall: true,
      conservativeClosingBalance: -5000,
      isConservativeShortfall: true,
      inflowSources: [],
      deficitReasons: [],
    },
  ],
};

describe("Cash Management views", () => {
  it("renders forecast positions, shortfall alerts, and overdue links", () => {
    mockState.permissions = [
      PERMISSIONS.CASH_FORECAST_VIEW,
      PERMISSIONS.CASH_PAYABLE_VIEW,
      PERMISSIONS.CASH_RECEIVABLE_VIEW,
    ];
    mockState.forecast = sampleForecast;
    mockState.payables = [
      {
        id: "pay-1",
        projectId: "proj-1",
        sourceType: "supplier_invoice",
        sourceId: "inv-1",
        sourceVersion: 1,
        dueDate: "2026-12-01",
        amountBase: 15000,
        currency: "SAR",
        priority: 1,
        paymentTerms: "Net 30",
        paid: false,
        paidDate: null,
        paidAmountBase: null,
        notes: null,
        createdAt: "2026-11-01T00:00:00Z",
        updatedAt: "2026-11-01T00:00:00Z",
        rowVersion: 1,
      },
    ];
    mockState.receivables = [];

    const html = renderApp(<CashForecastView />);
    expect(html).toContain("Cash alerts");
    expect(html).toContain("Shortfall");
    expect(html).toContain("/cash/payables");
  });

  it("renders Arabic forecast labels", () => {
    mockState.permissions = [PERMISSIONS.CASH_FORECAST_VIEW];
    mockState.forecast = sampleForecast;

    const html = renderApp(<CashForecastView />, "ar");
    expect(html).toContain("التوقعات النقدية");
    expect(html).toContain("عجز");
  });

  it("renders payables with overdue badge and hides Mark Paid without plan permission", () => {
    mockState.permissions = [PERMISSIONS.CASH_PAYABLE_VIEW];
    const html = renderApp(<PayablesView />);
    expect(html).toContain("Overdue");
    expect(html).not.toContain("Mark paid");
  });

  it("renders receivables with expected, collected, overdue, and retention summaries", () => {
    mockState.permissions = [
      PERMISSIONS.CASH_RECEIVABLE_VIEW,
      PERMISSIONS.CASH_RECEIVABLE_MANAGE,
    ];
    mockState.receivables = [
      {
        id: "recv-1",
        projectId: "proj-1",
        sourceType: "supplier_return",
        sourceId: "ret-1",
        sourceVersion: 1,
        expectedDate: "2099-01-01",
        amountBase: 1000,
        currency: "SAR",
        probabilityPct: 80,
        confidence: "high",
        received: false,
        receivedDate: null,
        receivedAmountBase: null,
        notes: null,
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
        rowVersion: 1,
      },
      {
        id: "recv-2",
        projectId: "proj-1",
        sourceType: "manual",
        sourceId: "manual-1",
        sourceVersion: 1,
        expectedDate: "2020-01-01",
        amountBase: 500,
        currency: "SAR",
        probabilityPct: 40,
        confidence: "low",
        received: false,
        receivedDate: null,
        receivedAmountBase: null,
        notes: "Overdue item",
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
        rowVersion: 1,
      },
      {
        id: "recv-3",
        projectId: "proj-1",
        sourceType: "payment_application",
        sourceId: "app-1",
        sourceVersion: 1,
        sourceParentId: "contract-1",
        expectedDate: "2026-01-01",
        amountBase: 2000,
        currency: "SAR",
        probabilityPct: 100,
        confidence: "high",
        received: true,
        receivedDate: "2026-01-15",
        receivedAmountBase: 1500,
        notes: null,
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-15T00:00:00Z",
        rowVersion: 2,
      },
      {
        id: "recv-4",
        projectId: "proj-1",
        sourceType: "retention_release",
        sourceId: "rel-1",
        sourceVersion: 1,
        sourceParentId: "contract-1",
        expectedDate: "2026-02-01",
        amountBase: 800,
        currency: "SAR",
        probabilityPct: 100,
        confidence: "high",
        received: false,
        receivedDate: null,
        receivedAmountBase: null,
        notes: null,
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
        rowVersion: 1,
      },
    ];
    mockState.receipts = [
      {
        id: "rcpt-1",
        receivableId: "recv-3",
        receivedDate: "2026-01-10",
        amountBase: 1500,
        actorId: "u1",
        notes: "First receipt",
        occurredAt: "2026-01-10T00:00:00Z",
      },
    ];

    const html = renderApp(<ReceivablesView />);
    expect(html).toContain("Expected and collected cash receipts");
    expect(html).toContain("Expected total");
    expect(html).toContain("Collected total");
    expect(html).toContain("Outstanding total");
    expect(html).toContain("Overdue outstanding");
    expect(html).toContain("Retention receivables");
    expect(html).not.toContain("The backend does not link retention releases to receivables.");
    expect(html).toContain("Expected amount, date, probability, and confidence come from the backend forecast data.");
    expect(html).not.toContain("The backend does not link receivables to payment applications, certificates, or retention releases.");
    expect(html).toContain("Supplier return");
    expect(html).toContain("Manual entry");
    expect(html).toContain("Payment application");
    expect(html).toContain("Retention release");
    expect(html).toContain("ret-1");
    expect(html).toContain("manual-1");
    expect(html).toContain("/contracts/payment-applications/app-1");
    expect(html).toContain("/contracts/contract-1/retention");
    expect(html).toContain("/procurement/return-notes/ret-1");
    expect(html).toContain("Overdue");
    expect(html).toContain("Mark received");
  });

  it("hides Mark received without receivable manage permission", () => {
    mockState.permissions = [PERMISSIONS.CASH_RECEIVABLE_VIEW];
    const html = renderApp(<ReceivablesView />);
    expect(html).toContain("Cash receivables");
    expect(html).not.toContain("Mark received");
  });
});
