import { expect, test, type Page } from "@playwright/test";

/**
 * Browser E2E verification for Phases 1–4 (RFQs, Cost Control, Cash Management,
 * and Planning & Site Execution) against the real Next.js app with network-boundary mocks.
 */

const PROJECT_ID = "11111111-1111-1111-1111-111111111111";

const PERMISSIONS = [
  "core.project.view",
  "core.work_package.view",
  "core.cost_code.view",
  "procurement.rfq.view",
  "procurement.rfq.create",
  "procurement.rfq.award",
  "procurement.price.view",
  "procurement.supplier.view",
  "cost.budget.view",
  "cost.budget.view_amounts",
  "cost.budget.create",
  "cost.ledger.view",
  "cost.period.view",
  "cost.period.prepare",
  "cash.receivable.view",
  "cash.receivable.manage",
  "cash.payable.view",
  "cash.payable.plan",
  "cash.forecast.view",
  "planning.daily_report.view",
  "planning.daily_report.create",
  "planning.progress.view",
  "planning.progress.verify",
  "planning.schedule.view",
  "planning.baseline.view",
];

const SAMPLE_USER = {
  id: "u-pm",
  tenantId: "t-1",
  email: "pm@bonyan.test",
  fullNameAr: "مدير المشروع",
  fullNameEn: "Project Manager",
  phone: null,
  jobTitle: null,
  status: "active",
  locale: "en",
  numerals: "western",
  calendarPref: "gregorian",
  timeZone: "Africa/Cairo",
  mfaEnabled: false,
  lastLoginAt: null,
  roles: ["project_manager"],
  permissions: PERMISSIONS,
};

const PROJECT = {
  id: PROJECT_ID,
  code: "NKH-B3",
  nameAr: "مجمع النخيل",
  nameEn: "Al Nakheel Complex",
  projectType: "building",
  contractCurrency: "SAR",
  status: "active",
  plannedStartDate: null,
  plannedEndDate: null,
};

async function setupMocks(page: Page) {
  await page.route("**/api/auth/login", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: SAMPLE_USER }),
    });
  });

  await page.route("**/api/auth/refresh", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: SAMPLE_USER }),
    });
  });

  await page.route("**/api/v1/platform/me/permissions**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        userId: SAMPLE_USER.id,
        tenantId: SAMPLE_USER.tenantId,
        projectId: PROJECT_ID,
        roles: SAMPLE_USER.roles,
        permissions: PERMISSIONS,
        hasProjectViewAll: true,
        visibleProjectIds: [PROJECT_ID],
        projectScope: null,
      }),
    });
  });

  await page.route("**/api/v1/platform/entitlements/me", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        tenantId: SAMPLE_USER.tenantId,
        planCode: "growth",
        modules: [
          { code: "core", status: "active" },
          { code: "procurement", status: "active" },
          { code: "cost", status: "active" },
          { code: "cash", status: "active" },
          { code: "planning", status: "active" },
        ],
      }),
    });
  });

  await page.route("**/api/v1/core/projects**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [PROJECT], page: 1, pageSize: 20, totalCount: 1 }),
    });
  });

  await page.route("**/api/v1/procurement/rfqs**", async (route) => {
    const url = route.request().url();
    if (url.includes("/rfqs/rfq-1")) {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: "rfq-1",
          rfqNumber: "RFQ-2026-001",
          projectId: PROJECT_ID,
          title: "Structural Steel",
          status: "awarded",
          deadlineAt: "2026-12-20T12:00:00Z",
          needByDate: "2026-12-25",
          instructions: null,
          sentAt: "2026-12-16T10:00:00Z",
          closedAt: "2026-12-16T12:00:00Z",
          awardedAt: "2026-12-16T14:00:00Z",
          awardedBy: "u-pm",
          awardReason: "Best score",
          awardOverrideReason: null,
          rowVersion: 3,
          lines: [
            {
              id: "l-1",
              purchaseRequestLineId: "req-l-1",
              workPackageId: "wp-1",
              costCodeId: "cc-1",
              materialId: null,
              description: "Rebar 16mm",
              quantity: 10,
              unitCode: "TON",
            },
          ],
          invitations: [],
          quotes: [],
          comparison: [],
          purchaseOrderId: "po-1",
        }),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        items: [
          {
            id: "rfq-1",
            rfqNumber: "RFQ-2026-001",
            projectId: PROJECT_ID,
            title: "Structural Steel",
            status: "awarded",
            deadlineAt: "2026-12-20T12:00:00Z",
            needByDate: null,
            instructions: null,
            sentAt: null,
            closedAt: null,
            awardedAt: null,
            awardedBy: null,
            awardReason: null,
            awardOverrideReason: null,
            rowVersion: 3,
            lines: [],
            invitations: [],
            quotes: [],
            comparison: [],
            purchaseOrderId: "po-1",
          },
        ],
        page: 1,
        pageSize: 50,
        totalCount: 1,
      }),
    });
  });

  await page.route("**/api/v1/procurement/suppliers**", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
  });

  await page.route("**/api/v1/cost/earned-value**", async (route) => {
    const url = route.request().url();
    if (url.includes("/s-curve")) {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          projectId: PROJECT_ID,
          workPackageId: null,
          from: "2026-01-01",
          to: "2026-12-16",
          formulaVersion: "ev-v1",
          points: [],
          missingInputs: ["schedule_baseline"],
        }),
      });
      return;
    }
    if (url.includes("/snapshots")) {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        projectId: PROJECT_ID,
        workPackageId: null,
        statusDate: "2026-12-16",
        formulaVersion: "ev-v1",
        budgetId: "bud-1",
        budgetVersion: 1,
        currency: "SAR",
        bac: 100000,
        plannedPercent: null,
        actualPercent: 25,
        accruedCost: 0,
        pv: null,
        ev: 25000,
        cv: 25000,
        sv: null,
        cpi: null,
        spi: null,
        missingInputs: ["schedule_baseline"],
      }),
    });
  });

  await page.route("**/api/v1/core/projects/**/work-packages**", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
  });

  await page.route("**/api/v1/cash/forecast**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        projectId: PROJECT_ID,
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
          },
        ],
      }),
    });
  });

  await page.route("**/api/v1/cash/payables**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [], hasMore: false }),
    });
  });

  await page.route("**/api/v1/cash/receivables**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [], hasMore: false }),
    });
  });

  await page.route("**/api/v1/planning/progress-entries**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([
        {
          id: "pe-1",
          entryNo: "PRG-001",
          projectId: PROJECT_ID,
          workPackageId: "wp-1",
          activityId: "act-1",
          zoneId: null,
          entryDate: "2026-12-16",
          method: "quantity",
          quantityDone: 50,
          cumulativeQuantity: 50,
          unitCode: "M3",
          reportedPct: 40,
          verifiedQty: null,
          verifiedPct: null,
          status: "submitted",
          enteredBy: "u-pm",
          verifiedBy: null,
          reason: null,
          version: 1,
          rowVersion: 1,
        },
      ]),
    });
  });
}

test.describe("Phases 1–4 E2E", () => {
  test("verifies RFQs, Earned Value, Cash Forecast, and Progress Verification", async ({ page }) => {
    await setupMocks(page);
    await page.addInitScript((pid) => {
      localStorage.setItem("bonyan_active_project", pid);
    }, PROJECT_ID);

    await page.goto("/en/login");
    await page.locator("#login-email").fill(SAMPLE_USER.email);
    await page.locator("#login-password").fill("Password123!");
    await page.locator('button[type="submit"]').click();
    await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });

    // Phase 1: RFQs register & detail
    await page.goto("/en/procurement/rfqs");
    await expect(page.getByText("RFQ-2026-001")).toBeVisible();
    await page.getByText("RFQ-2026-001").click();
    await expect(page.getByText("Rebar 16mm")).toBeVisible();

    // Phase 2: Earned Value
    await page.goto("/en/cost/earned-value");
    await expect(page.getByText("schedule_baseline")).toBeVisible();
    await expect(page.getByText("Unavailable").first()).toBeVisible();

    // Phase 3: Cash Forecast
    await page.goto("/en/cash/forecast");
    await expect(page.getByText("Cash alerts")).toBeVisible();
    await expect(page.getByText("Shortfall")).toBeVisible();

    // Phase 4: Progress & Verification
    await page.goto("/en/site/progress");
    await expect(page.getByText("PRG-001")).toBeVisible();
    await expect(page.getByText("Pending verification")).toBeVisible();
  });
});
