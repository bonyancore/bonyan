import { expect, test, type Page } from "@playwright/test";

/**
 * Purchase Orders — the procurement register and detail.
 *
 * The API is mocked at the network boundary so this runs against the real
 * Next.js app (routing, guards, i18n, React Query) without a live backend.
 */

const PROJECT_ID = "11111111-1111-1111-1111-111111111111";
const ORDER_ID = "33333333-3333-3333-3333-333333333333";

const PERMISSIONS = [
  "core.project.view",
  "procurement.purchase_order.view",
  "procurement.purchase_order.create",
  "procurement.purchase_order.issue",
  "procurement.purchase_order.cancel",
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

const purchaseOrder = (overrides: Record<string, unknown> = {}) => ({
  id: ORDER_ID,
  poNumber: "PO-1071",
  projectId: PROJECT_ID,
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
  versions: [
    {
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
      lines: [
        {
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
        },
      ],
    },
  ],
  ...overrides,
});

async function mockAuth(page: Page) {
  await page.route("**/api/auth/login", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({ accessToken: "mem-access-token-1", expiresIn: 900, user: SAMPLE_USER }),
    });
  });
  await page.route("**/api/auth/refresh", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({ accessToken: "mem-access-token-2", expiresIn: 900, user: SAMPLE_USER }),
    });
  });
  await page.route("**/api/auth/logout", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ok: true }) });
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
        version: 1,
        evaluatedOn: "2026-12-12",
        sections: [],
        modules: [
          {
            moduleCode: "procurement",
            sectionCode: "procurement",
            kind: "Module",
            storedStatus: "Active",
            effectiveStatus: "Active",
            source: "Plan",
            planCode: "growth",
            startsOn: null,
            endsOn: null,
            features: [],
            limits: {},
          },
        ],
      }),
    });
  });
  await page.route("**/api/v1/platform/notifications**", async (route) => {
    await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
  });
}

async function mockPurchaseOrders(page: Page, list: unknown[]) {
  await page.route("**/api/v1/core/projects**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [PROJECT], nextCursor: null }),
    });
  });
  await page.route("**/api/v1/procurement/purchase-orders**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: list, page: 1, pageSize: 50, totalCount: list.length }),
    });
  });
  await page.route(`**/api/v1/procurement/purchase-orders/${ORDER_ID}`, async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { ETag: '"3"' },
      body: JSON.stringify(list[0]),
    });
  });
}

async function signIn(page: Page, locale: "en" | "ar" = "en") {
  await page.goto(`/${locale}/login`);
  const email = page.locator("#login-email");
  await email.waitFor({ state: "visible" });
  const password = page.locator("#login-password");
  const submit = page.locator('button[type="submit"]');

  await expect(async () => {
    await email.fill("pm@bonyan.test");
    await password.fill("Secret123!");
    await expect(submit).toBeEnabled({ timeout: 1_000 });
  }).toPass({ timeout: 15_000 });

  await submit.click();
  await page.waitForURL((url) => !url.pathname.includes("/login"));
}

test.describe("Purchase orders", () => {
  test("lists orders and opens the detail", async ({ page }) => {
    await mockAuth(page);
    await mockPurchaseOrders(page, [purchaseOrder()]);
    await signIn(page);

    await page.goto("/en/procurement/purchase-orders");
    await expect(page.getByRole("heading", { name: "Purchase Orders" })).toBeVisible();
    await expect(page.getByRole("cell", { name: "PO-1071", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "Manual", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "Draft", exact: true })).toBeVisible();

    await page.getByRole("cell", { name: "PO-1071", exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/en/procurement/purchase-orders/${ORDER_ID}`));
    await expect(page.getByRole("cell", { name: "Cement bags" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Submit", exact: true })).toBeVisible();
  });

  test("renders the empty state", async ({ page }) => {
    await mockAuth(page);
    await mockPurchaseOrders(page, []);
    await signIn(page);

    await page.goto("/en/procurement/purchase-orders");
    await expect(page.getByText("No purchase orders yet")).toBeVisible();
  });

  test("renders in Arabic with RTL direction", async ({ page }) => {
    await mockAuth(page);
    await mockPurchaseOrders(page, [purchaseOrder()]);
    await signIn(page, "ar");

    await page.goto("/ar/procurement/purchase-orders");
    await expect(page.getByRole("cell", { name: "PO-1071", exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("cell", { name: "مسودة", exact: true })).toBeVisible();
  });

  test("captures desktop and phone screenshots in both locales", async ({ page }) => {
    await mockAuth(page);
    await mockPurchaseOrders(page, [purchaseOrder()]);
    await signIn(page);

    const shots: { name: string; width: number; height: number; path: string }[] = [
      { name: "en-desktop", width: 1440, height: 900, path: "/en/procurement/purchase-orders" },
      { name: "en-phone", width: 390, height: 844, path: "/en/procurement/purchase-orders" },
      { name: "ar-desktop", width: 1440, height: 900, path: "/ar/procurement/purchase-orders" },
      { name: "ar-phone", width: 390, height: 844, path: "/ar/procurement/purchase-orders" },
    ];

    for (const shot of shots) {
      await page.setViewportSize({ width: shot.width, height: shot.height });
      await page.goto(shot.path);
      await expect(page.getByRole("cell", { name: "PO-1071", exact: true })).toBeVisible();
      await page.screenshot({ path: `/tmp/proc-shots/register-${shot.name}.png`, fullPage: true });
    }

    for (const shot of shots) {
      await page.setViewportSize({ width: shot.width, height: shot.height });
      await page.goto(`${shot.path}/${ORDER_ID}`);
      await expect(page.locator("text=Cement bags >> visible=true").first()).toBeVisible();
      await page.screenshot({ path: `/tmp/proc-shots/detail-${shot.name}.png`, fullPage: true });
    }
  });
});
