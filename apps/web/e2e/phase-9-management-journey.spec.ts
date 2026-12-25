import { expect, test } from "@playwright/test";
import {
  PROJECT,
  PROJECT_ID,
  installActiveProject,
  json,
  makeUser,
  mockApi,
  mockSession,
  signIn,
} from "./phase-9-helpers";

/**
 * Phase 9 — Management journey: company portfolio → project command center →
 * reporting exceptions → source record → acknowledge → refreshed attention.
 */

const MANAGEMENT_PERMISSIONS = [
  "core.project.view",
  "core.work_package.view",
  "core.cost_code.view",
  "reporting.portfolio.view",
  "reporting.exception.view",
  "reporting.exception.acknowledge",
  "reporting.exception.dismiss",
  "reporting.approval_backlog.view",
  "procurement.purchase_order.view",
  "cost.budget.view",
  "cash.forecast.view",
  "platform.notification.view",
];

const portfolio = {
  schemaVersion: "1",
  period: { from: "2026-12-01", to: "2026-12-31", period: "month" },
  summary: {
    totalProjects: 2,
    activeProjects: 2,
    completedProjects: 0,
    delayedProjects: 1,
    attentionProjects: 1,
    pendingApprovals: 1,
    openExceptions: 1,
    criticalExceptions: 1,
  },
  projectHealth: { healthy: 1, attention: 0, critical: 1, notAssessed: 0 },
  financialOverview: {
    currency: "SAR",
    contractValueByCurrency: { SAR: 1000000 },
    budget: 900000,
    committed: 400000,
    accrued: 200000,
    invoiced: 100000,
    paid: 80000,
    collected: 60000,
    outstandingReceivables: 40000,
    retentionHeld: 5000,
    remainingBudget: 500000,
  },
  workQueue: {
    pendingApprovals: 1,
    pendingPurchaseRequests: 1,
    pendingPurchaseOrders: 1,
    pendingGoodsReceipts: 1,
    overdueDeliveries: 1,
    supplierInvoiceExceptions: 1,
    pendingPaymentBatches: 1,
    pendingCertificates: 0,
  },
  projects: {
    items: [
      {
        projectId: PROJECT_ID,
        code: "NKH-B3",
        nameAr: "مجمع النخيل",
        nameEn: "Al Nakheel Complex",
        status: "active",
        projectType: "building",
        clientNameEn: "Nakheel Development",
        projectManagerNameEn: "Project Manager",
        contractCurrency: "SAR",
        contractValue: 1000000,
        finance: {
          approvedBudget: 900000,
          committedCost: 400000,
          actualCost: 200000,
          financialUtilization: 44.4,
        },
        actualPct: 35,
        plannedPct: 40,
        health: "critical",
        openApprovals: 1,
        outstandingCertificates: 0,
        openExceptions: 1,
        lastActivityAt: "2026-12-20T09:00:00Z",
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
  },
  recentActivity: [
    {
      id: "act-1",
      at: "2026-12-20T09:00:00Z",
      moduleCode: "procurement",
      entityType: "purchase_order",
      entityId: "po-1",
      projectId: PROJECT_ID,
      projectCode: "NKH-B3",
      action: "updated",
      userId: "u-pm",
    },
  ],
  generatedAt: "2026-12-20T10:00:00Z",
};

const dashboard = {
  projectId: PROJECT_ID,
  code: "NKH-B3",
  nameAr: "مجمع النخيل",
  nameEn: "Al Nakheel Complex",
  status: "active",
  asOf: "2026-12-20",
  plannedPct: 40,
  actualPct: 35,
  tradesLate: 1,
  tradesAtRisk: 1,
  cost: {
    currency: "SAR",
    budget: 900000,
    committed: 400000,
    accrued: 200000,
    invoiced: 100000,
    paid: 80000,
    cpi: 0.95,
    spi: 0.88,
    eac: 950000,
    overrun: 50000,
  },
  procurementPipeline: { requested: 2, ordered: 2, delivered: 1, invoiced: 1 },
};

const po = {
  id: "po-1",
  poNumber: "PO-2026-001",
  projectId: PROJECT_ID,
  supplierId: "sup-1",
  origin: "manual",
  status: "issued",
  currentVersionNo: 1,
  pendingVersionNo: null,
  approvalInstanceId: null,
  issuedAt: "2026-12-12T10:00:00Z",
  issuedBy: "u-pm",
  cancelReason: null,
  rowVersion: 1,
  versions: [
    {
      id: "po-v1",
      versionNo: 1,
      status: "issued",
      orderDate: "2026-12-10",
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
      approvedBy: "u-pm",
      approvedAt: "2026-12-11T10:00:00Z",
      lines: [
        {
          id: "po-line-1",
          lineNo: 1,
          purchaseRequestLineId: null,
          quoteLineId: null,
          materialId: null,
          description: "Rebar 16mm",
          quantity: 10,
          unitCode: "TON",
          unitPrice: 4500,
          discountPct: 0,
          vatRatePct: 0,
          lineAmount: 45000,
          lineVatAmount: 0,
          workPackageId: "wp-1",
          costCodeId: "cc-1",
          neededByDate: "2026-12-25",
          receiptRequired: true,
          leadTimeDays: 0,
          schedule: [],
        },
      ],
    },
  ],
};

function createWorld() {
  const user = makeUser(MANAGEMENT_PERMISSIONS);
  let acknowledged = false;
  let acknowledgeCalls = 0;
  let exception: Record<string, unknown> = {
    id: "exc-1",
    ruleCode: "PO_PRICE_VARIANCE",
    category: "invoicing",
    severity: "critical",
    state: "open",
    projectId: PROJECT_ID,
    workPackageId: null,
    refType: "purchase_order",
    refId: "po-1",
    titleAr: "سعر الفاتورة أعلى من سعر أمر الشراء",
    titleEn: "Invoice price is above the PO line price",
    measureAmount: 2250,
    firstSeenAt: "2026-12-19T08:00:00Z",
    lastSeenAt: "2026-12-20T08:00:00Z",
    snoozedUntil: null,
    rowVersion: 1,
    resolvedAt: null,
    resolvedReason: null,
  };

  const handler = async ({ route, path, method }: Parameters<NonNullable<Parameters<typeof mockApi>[1]["handler"]>>[0]) => {
    if (path === "/api/v1/company/portfolio" && method === "GET") {
      await json(route, portfolio);
      return true;
    }
    if (path === `/api/v1/core/projects/${PROJECT_ID}` && method === "GET") {
      await json(route, PROJECT);
      return true;
    }
    if (path === `/api/v1/reporting/projects/${PROJECT_ID}/dashboard` && method === "GET") {
      await json(route, dashboard);
      return true;
    }
    if (path === `/api/v1/reporting/projects/${PROJECT_ID}/trade-scorecard` && method === "GET") {
      await json(route, []);
      return true;
    }
    if (path === `/api/v1/reporting/projects/${PROJECT_ID}/kpi-trends` && method === "GET") {
      await json(route, {
        projectId: PROJECT_ID,
        asOfDates: [],
        series: { committed: [], paid: [], approvals: [] },
      });
      return true;
    }
    if (path === "/api/v1/reporting/approval-backlog" && method === "GET") {
      await json(route, []);
      return true;
    }
    if (path === "/api/v1/cash/forecast" && method === "GET") {
      await json(route, {
        projectId: PROJECT_ID,
        startWeek: "2026-12-14",
        weeks: 13,
        lowestBalance: 100000,
        deficitWeeks: 0,
        generatedAt: "2026-12-20T10:00:00Z",
        positions: [],
      });
      return true;
    }
    if (path === "/api/v1/reporting/exceptions/summary" && method === "GET") {
      await json(
        route,
        acknowledged ? [] : [{ severity: "critical", category: "invoicing", count: 1 }],
      );
      return true;
    }
    if (path === "/api/v1/reporting/exceptions/exc-1/acknowledge" && method === "POST") {
      acknowledgeCalls += 1;
      acknowledged = true;
      exception = {
        ...exception,
        state: "acknowledged",
        rowVersion: 2,
        acknowledgedBy: "u-pm",
        acknowledgedAt: "2026-12-20T11:00:00Z",
      };
      await json(route, exception);
      return true;
    }
    if (path === "/api/v1/reporting/exceptions" && method === "GET") {
      await json(route, [exception]);
      return true;
    }
    if (path === `/api/v1/core/projects/${PROJECT_ID}` && method === "GET") {
      await json(route, PROJECT);
      return true;
    }
    if (path === "/api/v1/procurement/purchase-orders/po-1" && method === "GET") {
      await json(route, po, 200, { ETag: '"1"' });
      return true;
    }
    if (path === "/api/v1/procurement/purchase-orders" && method === "GET") {
      await json(route, { items: [po], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }
    if (path === "/api/v1/procurement/suppliers" && method === "GET") {
      await json(route, []);
      return true;
    }
    if (path === "/api/v1/procurement/goods-receipts" && method === "GET") {
      await json(route, { items: [], page: 1, pageSize: 100, totalCount: 0 });
      return true;
    }
    if (path === "/api/v1/procurement/supplier-invoices" && method === "GET") {
      await json(route, { items: [], page: 1, pageSize: 100, totalCount: 0 });
      return true;
    }
    if (path === "/api/v1/procurement/payment-batches" && method === "GET") {
      await json(route, { items: [], page: 1, pageSize: 100, totalCount: 0 });
      return true;
    }
    return false;
  };

  return {
    user,
    handler,
    get acknowledgeCalls() {
      return acknowledgeCalls;
    },
  };
}

test.describe("Phase 9 — Management journey", () => {
  test("portfolio → project command center → exception → source → acknowledge → refreshed attention", async ({
    page,
  }) => {
    test.setTimeout(90_000);
    const world = createWorld();
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    // Company Command Center
    await page.goto("/en/portfolio");
    await expect(page.getByRole("heading", { name: "Company Command Center" })).toBeVisible();
    await expect(page.getByText("Critical exceptions").first()).toBeVisible();
    const projectLink = page.getByRole("link", { name: "NKH-B3", exact: true });
    await expect(projectLink).toBeVisible();
    await expect(projectLink).toHaveAttribute("href", `/en/projects/${PROJECT_ID}`);
    await expect(page.getByRole("cell", { name: "Al Nakheel Complex", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "critical", exact: true })).toBeVisible();

    // Project command center
    await page.goto("/en/dashboard");
    await expect(page.getByRole("heading", { name: "Project command center" })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Needs attention" })).toBeVisible();
    await expect(page.getByText("invoicing: 1")).toBeVisible();
    const exceptionsLink = page.getByRole("link", { name: "Open exceptions", exact: true });
    await expect(exceptionsLink).toBeVisible();
    await exceptionsLink.click();
    await expect(page).toHaveURL(/\/en\/reporting\/exceptions/);

    // Exceptions list → source record → acknowledge
    await expect(page.getByRole("heading", { name: "Reporting Exceptions" })).toBeVisible();
    await expect(page.getByText("Invoice price is above the PO line price")).toBeVisible();
    await expect(page.getByText(/invoicing · open · PO_PRICE_VARIANCE/)).toBeVisible();
    await page.getByRole("link", { name: "View source", exact: true }).click();
    await expect(page).toHaveURL(/\/en\/procurement\/purchase-orders\/po-1/);
    await expect(page.getByText("PO-2026-001").first()).toBeVisible();
    await expect(page.getByRole("cell", { name: "Rebar 16mm" })).toBeVisible();

    await page.goto("/en/reporting/exceptions");
    await page.getByRole("button", { name: "Acknowledge", exact: true }).click();
    expect(world.acknowledgeCalls).toBe(1);
    await expect(page.getByText(/invoicing · acknowledged · PO_PRICE_VARIANCE/)).toBeVisible();
    await expect(page.getByRole("button", { name: "Acknowledge", exact: true })).toBeHidden();

    // Refreshed command center no longer shows the acknowledged exception
    await page.goto("/en/dashboard");
    await expect(page.getByText("Nothing needs your attention right now.")).toBeVisible();
    await expect(page.getByText("invoicing: 1")).toHaveCount(0);
  });

  test("renders portfolio and dashboard in Arabic with RTL direction", async ({ page }) => {
    const world = createWorld();
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email, "ar");

    await page.goto("/ar/portfolio");
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("heading", { name: "مركز قيادة الشركة" })).toBeVisible();
    await expect(page.getByRole("link", { name: "NKH-B3", exact: true })).toBeVisible();

    await page.goto("/ar/dashboard");
    await expect(page.getByRole("heading", { name: "مركز قيادة المشروع" })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  });
});
