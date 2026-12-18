import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import type { ProjectDashboard } from "@/features/reporting/api";
import { formats } from "@/i18n/formats";

const mockState = vi.hoisted(() => ({
  dashboard: undefined as ProjectDashboard | undefined,
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "p1",
    activeProject: { id: "p1", contractCurrency: "EGP", nameAr: "Nile Tower" },
  }),
}));

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: { user: { tenantId: string } }) => unknown) =>
    selector({ user: { tenantId: "t1" } }),
}));

vi.mock("@/features/reporting/queries", () => ({
  useProjectDashboard: () => ({
    data: mockState.dashboard,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useTradeScorecard: () => ({
    data: [],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useReportingExceptionSummary: () => ({
    data: [],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
}));

vi.mock("@/features/cash/api", () => ({
  getCashForecast: async () => ({ positions: [] }),
}));
vi.mock("@/features/approvals/api", () => ({
  listApprovalBacklog: async () => [],
}));
vi.mock("@/features/purchase-orders/api", () => ({
  listPurchaseOrders: async () => ({ data: { items: [] } }),
}));
vi.mock("@/features/goods-receipts/api", () => ({
  listGoodsReceipts: async () => ({ items: [] }),
}));
vi.mock("@/features/supplier-invoices/api", () => ({
  listSupplierInvoices: async () => ({ items: [] }),
}));
vi.mock("./cash-flow-chart", () => ({
  CashFlowChart: () => <div data-testid="cash-flow" />,
}));
vi.mock("@/i18n/navigation", () => ({
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
}));

vi.mock("@/features/projects/queries", () => ({
  useProjectDetails: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
}));

import DashboardView from "./dashboard-view";

function renderApp(locale: "ar" | "en" = "en") {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider
        locale={locale}
        messages={locale === "ar" ? arMessages : enMessages}
        formats={formats}
      >
        <DashboardView />
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

const sampleDashboard: ProjectDashboard = {
  projectId: "p1",
  code: "PRJ-001",
  nameAr: "Nile Tower",
  status: "ACTIVE",
  asOf: "2026-12-18",
  plannedPct: 0.6,
  actualPct: 0.45,
  tradesLate: 2,
  tradesAtRisk: 1,
  cost: {
    currency: "EGP",
    budget: null,
    committed: 1_000_000,
    accrued: null,
    invoiced: null,
    paid: 250_000,
    cpi: null,
    spi: 0.92,
    eac: 1_300_000,
    overrun: 300_000,
  },
};

describe("DashboardView command center", () => {
  it("shows progress behind plan and separates financial measures", () => {
    mockState.dashboard = sampleDashboard;
    const html = renderApp("en");
    expect(html).toContain("Project command center");
    expect(html).toContain("PRJ-001");
    expect(html).toContain("Committed cost");
    expect(html).toContain("Forecast vs budget");
    expect(html).toContain("15 points behind plan");
    expect(html).not.toContain("ahead of plan");
    expect(html).not.toContain("approved variations");
    expect(html).not.toContain("Paid to date");
    expect(html).not.toContain("Committed value");
  });

  it("renders null measures as unavailable instead of zero", () => {
    mockState.dashboard = sampleDashboard;
    const html = renderApp("en");
    expect(html).toContain("No data yet");
    expect(html).toContain("0.92");
  });

  it("renders Arabic labels", () => {
    mockState.dashboard = sampleDashboard;
    const html = renderApp("ar");
    expect(html).toContain("مركز قيادة المشروع");
    expect(html).toContain("متأخر عن الخطة");
    expect(html).toContain("التكلفة الملتزم بها");
  });

  it("hides cost measures when the dashboard omits cost", () => {
    mockState.dashboard = { ...sampleDashboard, cost: null };
    const html = renderApp("en");
    expect(html).toContain("Cost figures are hidden");
    expect(html).not.toContain("Committed cost");
  });
});
