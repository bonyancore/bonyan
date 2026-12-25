import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { ApiError } from "@/lib/api/client";
import type { PurchaseOrder, PurchaseOrderLine, PurchaseOrderVersion } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  orders: [] as PurchaseOrder[],
  detail: undefined as PurchaseOrder | undefined,
  listError: null as unknown,
  detailError: null as unknown,
  hasProject: true,
}));

vi.mock("./queries", () => ({
  usePurchaseOrders: () => ({
    data: mockState.listError ? undefined : { data: { items: mockState.orders } },
    isLoading: false,
    isError: Boolean(mockState.listError),
    error: mockState.listError,
    refetch: vi.fn(),
  }),
  usePurchaseOrder: () => ({
    data: mockState.detailError ? undefined : mockState.detail ? { data: mockState.detail } : undefined,
    isLoading: false,
    isError: Boolean(mockState.detailError),
    error: mockState.detailError,
    refetch: vi.fn(),
  }),
  useSubmitPurchaseOrder: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useIssuePurchaseOrder: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useAcknowledgePurchaseOrder: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useShortClosePurchaseOrder: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useCancelPurchaseOrder: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useCreatePurchaseOrderAmendment: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useReplacePurchaseOrderAmendment: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useReplacePurchaseOrderDraft: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useCreatePurchaseOrder: () => ({ mutate: vi.fn(), isPending: false }),
  useSuppliers: () => ({ data: { data: [] }, isLoading: false }),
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

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: mockState.hasProject ? "proj-1" : undefined,
    activeProject: mockState.hasProject ? { id: "proj-1", contractCurrency: "SAR" } : undefined,
  }),
}));

vi.mock("./components/procurement-nav", () => ({
  ProcurementNav: () => null,
}));

vi.mock("./components/purchase-order-create-form", () => ({
  PurchaseOrderCreateForm: () => <div>create-form</div>,
}));

import { PurchaseOrderDetail } from "./components/purchase-order-detail";
import { PurchaseOrdersManager } from "./components/purchase-orders-manager";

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

const line = (overrides: Partial<PurchaseOrderLine> = {}): PurchaseOrderLine => ({
  id: "l1",
  lineNo: 1,
  purchaseRequestLineId: null,
  quoteLineId: null,
  materialId: null,
  description: "Cement bags",
  quantity: 10,
  unitCode: "bag",
  unitPrice: 4500,
  discountPct: 0,
  vatRatePct: 0,
  lineAmount: 45000,
  lineVatAmount: 0,
  workPackageId: "wp-1",
  costCodeId: "cc-1",
  neededByDate: "2026-12-20",
  receiptRequired: true,
  leadTimeDays: 0,
  schedule: [],
  ...overrides,
});

const version = (overrides: Partial<PurchaseOrderVersion> = {}): PurchaseOrderVersion => ({
  id: "v1",
  versionNo: 1,
  status: "draft",
  orderDate: "2026-12-01",
  currency: "SAR",
  paymentTermsCode: null,
  creditDays: 0,
  fxRate: 1,
  headerDiscountAmount: 0,
  transportAmount: 0,
  transportVatRatePct: 0,
  subtotalAmount: 45000,
  vatAmount: 0,
  totalAmount: 45000,
  baseTotalAmount: 45000,
  otherChargesAmount: 0,
  budgetDecision: "within_budget",
  changeReason: null,
  approvedBy: null,
  approvedAt: null,
  lines: [line()],
  ...overrides,
});

const order = (overrides: Partial<PurchaseOrder> = {}): PurchaseOrder => ({
  id: "po-1",
  poNumber: "PO-1071",
  projectId: "proj-1",
  supplierId: "sup-1",
  origin: "manual",
  status: "draft",
  currentVersionNo: 1,
  pendingVersionNo: null,
  approvalInstanceId: null,
  issuedAt: null,
  issuedBy: null,
  cancelReason: null,
  rowVersion: 3,
  versions: [version()],
  ...overrides,
});

describe("Purchase Orders screens", () => {
  it("renders the register with origin, status and total", () => {
    mockState.hasProject = true;
    mockState.permissions = ["procurement.purchase_order.view", "procurement.purchase_order.create"];
    mockState.listError = null;
    mockState.orders = [order()];

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain("PO-1071");
    expect(html).toContain("Manual");
    expect(html).toContain("Draft");
    expect(html).toContain("45,000");
  });

  it("renders the KPI summary strip", () => {
    mockState.orders = [order()];
    mockState.listError = null;

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain("Open orders");
    expect(html).toContain("Committed value");
  });

  it("hides the create action without create permission", () => {
    mockState.permissions = ["procurement.purchase_order.view"];
    mockState.orders = [order()];

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).not.toContain("New purchase order");
  });

  it("shows the create action with create permission", () => {
    mockState.permissions = ["procurement.purchase_order.view", "procurement.purchase_order.create"];
    mockState.orders = [order()];

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain("New purchase order");
  });

  it("renders the empty state when there are no orders", () => {
    mockState.permissions = ["procurement.purchase_order.view"];
    mockState.orders = [];

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain("No purchase orders yet");
  });

  it("asks for a project when none is active", () => {
    mockState.hasProject = false;
    mockState.orders = [];

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain("No active project");
    mockState.hasProject = true;
  });

  it("renders a translated error when the list fails", () => {
    mockState.permissions = ["procurement.purchase_order.view"];
    mockState.listError = new ApiError(403, { title: "Forbidden", status: 403 });

    const html = renderApp(<PurchaseOrdersManager />, "en");
    expect(html).toContain('role="alert"');
    expect(html).toContain("You do not have permission to perform this action.");
  });

  it("renders the detail with lines and allowed lifecycle actions", () => {
    mockState.permissions = [
      "procurement.purchase_order.view",
      "procurement.purchase_order.create",
      "procurement.purchase_order.cancel",
    ];
    mockState.detailError = null;
    mockState.detail = order();

    const html = renderApp(<PurchaseOrderDetail orderId="po-1" />, "en");
    expect(html).toContain("PO-1071");
    expect(html).toContain("Cement bags");
    expect(html).toContain(">Submit<");
    expect(html).toContain("Cancel order");
    expect(html).not.toContain(">Issue<");
  });

  it("hides lifecycle actions without their permission", () => {
    mockState.permissions = ["procurement.purchase_order.view"];
    mockState.detail = order();

    const html = renderApp(<PurchaseOrderDetail orderId="po-1" />, "en");
    expect(html).not.toContain(">Submit<");
    expect(html).not.toContain("Cancel order");
  });

  it("offers issue only when approved and permitted", () => {
    mockState.permissions = ["procurement.purchase_order.view", "procurement.purchase_order.issue"];
    mockState.detail = order({ status: "approved" });

    const html = renderApp(<PurchaseOrderDetail orderId="po-1" />, "en");
    expect(html).toContain(">Issue<");
    expect(html).not.toContain(">Submit<");
  });

  it("renders a translated error when the order cannot be loaded", () => {
    mockState.permissions = ["procurement.purchase_order.view"];
    mockState.detailError = new ApiError(404, { title: "Not found", status: 404 });

    const html = renderApp(<PurchaseOrderDetail orderId="po-404" />, "en");
    expect(html).toContain('role="alert"');
  });

  it("renders no submit or issue action once the order is issued", () => {
    mockState.permissions = [
      "procurement.purchase_order.view",
      "procurement.purchase_order.create",
      "procurement.purchase_order.issue",
    ];
    mockState.detailError = null;
    mockState.detail = order({ status: "issued" });

    const html = renderApp(<PurchaseOrderDetail orderId="po-1" />, "en");
    expect(html).toContain("PO-1071");
    expect(html).not.toContain(">Submit<");
    expect(html).not.toContain(">Issue<");
  });

  it("renders Arabic labels for the same order", () => {
    mockState.permissions = ["procurement.purchase_order.view", "procurement.purchase_order.create"];
    mockState.detailError = null;
    mockState.detail = order();

    const html = renderApp(<PurchaseOrderDetail orderId="po-1" />, "ar");
    expect(html).toContain("PO-1071");
    expect(html).toContain("مسودة");
    expect(html).toContain("تقديم");
  });
});
