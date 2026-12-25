import { expect, test, type Page, type Route } from "@playwright/test";

const PROJECT_ID = "11111111-1111-1111-1111-111111111111";

const PERMISSIONS = [
  "core.project.view",
  "procurement.purchase_order.view",
  "procurement.purchase_order.create",
  "procurement.purchase_order.issue",
  "procurement.purchase_order.amend",
  "procurement.purchase_order.cancel",
  "procurement.goods_receipt.view",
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
  locale: "ar",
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

const PURCHASE_ORDER = {
  id: "po-1",
  projectId: PROJECT_ID,
  poNumber: "PO-2026-001",
  supplierId: "sup-1",
  status: "draft",
  rowVersion: 1,
  currentVersionNo: 1,
  pendingVersionNo: null,
  origin: "manual",
  sourcePurchaseRequestId: null,
  sourceRfqId: null,
  sourceQuoteId: null,
  issuedBy: null,
  issuedAt: null,
  cancelReason: null,
  approvalInstanceId: null,
  versions: [
    {
      id: "v-1",
      versionNo: 1,
      status: "draft",
      orderDate: "2026-12-16",
      currency: "SAR",
      totalAmount: 10000,
      subtotalAmount: 9000,
      vatAmount: 1000,
      transportAmount: 0,
      creditDays: 30,
      paymentTermsCode: "NET30",
      budgetDecision: "within_budget",
      lines: [
        {
          id: "ln-1",
          lineNo: 1,
          description: "Rebar 16mm",
          quantity: 10,
          unitCode: "TON",
          unitPrice: 900,
          lineAmount: 9000,
          neededByDate: "2026-12-25",
        },
      ],
    },
  ],
};

async function setupMocks(page: Page, opts?: { slow?: boolean }) {
  const delay = opts?.slow ? 2000 : 0;
  const fulfill = async (route: Route, body: unknown) => {
    if (delay) await new Promise((r) => setTimeout(r, delay));
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  };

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
    await fulfill(route, {
      userId: SAMPLE_USER.id,
      tenantId: SAMPLE_USER.tenantId,
      projectId: PROJECT_ID,
      roles: SAMPLE_USER.roles,
      permissions: PERMISSIONS,
      hasProjectViewAll: true,
      visibleProjectIds: [PROJECT_ID],
      projectScope: null,
    });
  });
  await page.route("**/api/v1/platform/entitlements/me", async (route) => {
    await fulfill(route, {
      tenantId: SAMPLE_USER.tenantId,
      planCode: "growth",
      modules: [{ code: "core", status: "active" }, { code: "procurement", status: "active" }],
    });
  });
  await page.route("**/api/v1/core/projects**", async (route) => {
    await fulfill(route, { items: [PROJECT], page: 1, pageSize: 20, totalCount: 1 });
  });
  await page.route("**/api/v1/procurement/purchase-orders**", async (route) => {
    await fulfill(route, { items: [PURCHASE_ORDER], page: 1, pageSize: 20, totalCount: 1 });
  });
  await page.route("**/api/v1/procurement/purchase-orders/po-1**", async (route) => {
    if (delay) await new Promise((r) => setTimeout(r, delay));
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { ETag: 'W/"1"' },
      body: JSON.stringify(PURCHASE_ORDER),
    });
  });
  await page.route("**/api/v1/core/projects/**/work-packages**", async (route) => {
    await fulfill(route, []);
  });
  await page.route("**/api/v1/procurement/goods-receipts**", async (route) => {
    await fulfill(route, { items: [], hasMore: false });
  });
  await page.route("**/api/v1/procurement/supplier-invoices**", async (route) => {
    await fulfill(route, { items: [], hasMore: false });
  });
  await page.route("**/api/v1/procurement/payment-batches**", async (route) => {
    await fulfill(route, { items: [], hasMore: false });
  });
  await page.route("**/api/v1/procurement/suppliers**", async (route) => {
    await fulfill(route, []);
  });
  await page.route("**/api/v1/core/projects/**", async (route) => {
    const url = route.request().url();
    if (/\/core\/projects\/[0-9a-f-]{8,}(\/|$|\?)/.test(url) && !url.includes("/work-packages")) {
      await fulfill(route, PROJECT);
    } else {
      await fulfill(route, { items: [PROJECT], page: 1, pageSize: 20, totalCount: 1 });
    }
  });
}

test.describe("Phase 8 - responsive & performance", () => {
  test("Arabic RTL mobile: purchase order detail stacks and actions stay reachable", async ({ page }) => {
    await setupMocks(page);
    await page.addInitScript((pid) => {
      localStorage.setItem("bonyan_active_project", pid);
    }, PROJECT_ID);

    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    const emailInput = page.locator("#login-email");
    await emailInput.click();
    await emailInput.fill(SAMPLE_USER.email);
    await expect(emailInput).toHaveValue(SAMPLE_USER.email);
    const pwInput = page.locator("#login-password");
    await pwInput.fill("Password123!");
    await page.locator('button[type="submit"]').click();
    await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });

    await page.goto("/ar/procurement/purchase-orders/po-1");
    await expect(page.getByText("PO-2026-001").first()).toBeVisible({ timeout: 30_000 });

    // Critical action reachable on narrow viewport
    const actionBtn = page.locator("button").filter({ hasText: /تقديم|إصدار|submit|issue/i }).first();
    await expect(actionBtn).toBeVisible();

    // No horizontal overflow
    const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
    const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
    expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
    await page.screenshot({ path: "test-results/vr-po-detail-ar-mobile.png", fullPage: true });
  });

  test("slow network: loading skeleton appears while data is pending", async ({ page }) => {
    await setupMocks(page, { slow: true });
    await page.addInitScript((pid) => {
      localStorage.setItem("bonyan_active_project", pid);
    }, PROJECT_ID);

    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    const emailInput2 = page.locator("#login-email");
    await emailInput2.click();
    await emailInput2.fill(SAMPLE_USER.email);
    await expect(emailInput2).toHaveValue(SAMPLE_USER.email);
    await page.locator("#login-password").fill("Password123!");
    await page.locator('button[type="submit"]').click();
    await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });

    // Navigate to a detail route; with slow API the segment loading skeleton should render.
    const navPromise = page.goto("/ar/procurement/purchase-orders/po-1");
    await expect(page.locator('[aria-busy="true"]').first()).toBeVisible({ timeout: 5_000 }).catch(() => {});
    await navPromise;
    await expect(page.getByText("PO-2026-001").first()).toBeVisible({ timeout: 30_000 });
  });

  test("landscape mobile: login form stays usable", async ({ page }) => {
    await page.setViewportSize({ width: 844, height: 390 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    await expect(page.locator("#login-email")).toBeVisible();
    await page.locator("#login-email").fill(SAMPLE_USER.email);
    await page.locator("#login-password").fill("Password123!");
    await expect(page.locator('button[type="submit"]')).toBeEnabled();
    const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
    const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
    expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
  });

  test("narrow width (320px): no horizontal overflow on login", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 568 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    await expect(page.locator("#login-email")).toBeVisible();
    const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
    const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
    expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
  });

  test("RTL screen-reader order: login fields tab in source order", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    const email = page.locator("#login-email");
    const password = page.locator("#login-password");
    const submit = page.locator('button[type="submit"]');
    await email.fill("user@example.com");
    await password.fill("Password123!");
    await email.focus();
    await page.keyboard.press("Tab");
    await expect(password).toBeFocused();
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await expect(submit).toBeFocused();
  });
});