import { expect, test } from "@playwright/test";
import {
  BASE_URL,
  OTHER_PROJECT,
  OTHER_PROJECT_ID,
  PROJECT,
  PROJECT_ID,
  installActiveProject,
  json,
  makeUser,
  mockApi,
  mockSession,
  problem,
  signIn,
} from "./phase-9-helpers";

/**
 * Phase 9 — Authorization, tenant isolation, and session boundary checks.
 */

test.describe("Phase 9 — Authorization and session", () => {
  test("redirects unauthenticated protected routes to login with next", async ({ page }) => {
    await page.goto("/en/procurement/purchase-orders");
    await page.waitForURL(/\/en\/login\?next=/);
    const url = new URL(page.url());
    expect(url.searchParams.get("next")).toBe("/procurement/purchase-orders");
    await expect(page.locator("#login-email")).toBeVisible();
  });

  test("separates operator console auth from tenant auth", async ({ browser }) => {
    // Operator route without operator cookie → operator login
    const context1 = await browser.newContext();
    const page1 = await context1.newPage();
    await page1.goto("/en/operator/tenants");
    await page1.waitForURL(/\/en\/operator\/login/);
    expect(new URL(page1.url()).searchParams.get("next")).toBe("/operator/tenants");
    await context1.close();

    // Tenant refresh cookie alone does not open the operator console
    const context2 = await browser.newContext();
    await context2.addCookies([
      { name: "bonyan_rt", value: "tenant-refresh-token", url: BASE_URL },
    ]);
    const page2 = await context2.newPage();
    await page2.goto("/en/operator/tenants");
    await page2.waitForURL(/\/en\/operator\/login/);
    await context2.close();

    // Operator cookie alone does not open tenant routes
    const context3 = await browser.newContext();
    await context3.addCookies([{ name: "bonyan_op", value: "operator-token", url: BASE_URL }]);
    const page3 = await context3.newPage();
    await page3.goto("/en/dashboard");
    await page3.waitForURL(/\/en\/login\?next=/);
    await context3.close();
  });

  test("shows access restricted for forbidden module routes and portfolio without permission", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view", "platform.notification.view"]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT],
      handler: async ({ route, path }) => {
        if (path === "/api/v1/company/portfolio") {
          await problem(route, 403, "Forbidden");
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.goto("/en/contracts");
    await expect(page.getByText("Access restricted").first()).toBeVisible();
    await expect(
      page.getByText("Your role does not have permission to view this section.").first(),
    ).toBeVisible();

    await page.goto("/en/contracts/c-1/retention");
    await expect(page.getByText("Access restricted").first()).toBeVisible();

    await page.goto("/en/portfolio");
    await expect(page.getByText("Access denied").first()).toBeVisible();
    await expect(page.getByText("You do not have permission to view the company portfolio.")).toBeVisible();
  });

  test("restricts visible projects to the user's project membership", async ({ page }) => {
    const user = makeUser([
      "core.project.view",
      "procurement.purchase_order.view",
      "platform.notification.view",
    ]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT, OTHER_PROJECT],
      hasProjectViewAll: false,
      visibleProjectIds: [PROJECT_ID],
      handler: async ({ route, path, method }) => {
        if (path === "/api/v1/procurement/purchase-orders" && method === "GET") {
          await json(route, { items: [], page: 1, pageSize: 25, totalCount: 0 });
          return true;
        }
        return false;
      },
    });
    // A project the user cannot see is stored as active before load.
    await installActiveProject(page, OTHER_PROJECT_ID);
    await signIn(page, user.email);

    await page.goto("/en/procurement/purchase-orders");
    await expect(page.getByRole("heading", { name: "Purchase Orders" })).toBeVisible();
    await expect(page.getByText("Al Nakheel Complex").first()).toBeVisible();
    await expect(page.getByText("Other Project")).toHaveCount(0);
    await expect
      .poll(() => page.evaluate(() => localStorage.getItem("bonyan_active_project")))
      .toBe(PROJECT_ID);
  });

  test("redirects to login when the refresh session has expired", async ({ browser }) => {
    const context = await browser.newContext();
    await context.addCookies([
      { name: "bonyan_rt", value: "expired-refresh-token", url: BASE_URL },
    ]);
    const page = await context.newPage();
    await page.route("**/api/auth/refresh", async (route) => {
      await problem(route, 401, "Unauthorized");
    });
    await page.goto("/en/dashboard");
    await page.waitForURL(/\/en\/login/);
    await expect(page.locator("#login-email")).toBeVisible();
    await context.close();
  });

  test("does not leak cached data when a different tenant signs in", async ({ page }) => {
    const userA = makeUser(
      ["core.project.view", "procurement.purchase_order.view", "platform.notification.view"],
      { id: "u-a", tenantId: "t-a", email: "a@bonyan.test", fullNameEn: "Tenant A PM" },
    );
    const userB = makeUser(
      ["core.project.view", "procurement.purchase_order.view", "platform.notification.view"],
      { id: "u-b", tenantId: "t-b", email: "b@bonyan.test", fullNameEn: "Tenant B PM" },
    );
    let activeUser = userA;
    const worldA = {
      project: PROJECT,
      poNumber: "PO-A-001",
    };
    const worldB = {
      project: OTHER_PROJECT,
      poNumber: "PO-B-002",
    };

    await mockSession(page, {
      user: userA,
      userForEmail: (email) => {
        activeUser = email.startsWith("a@") ? userA : userB;
        return activeUser;
      },
    });
    await mockApi(page, {
      user: () => activeUser,
      projects: () => [activeUser.tenantId === "t-a" ? worldA.project : worldB.project],
      handler: async ({ route, path, method }) => {
        if (path === "/api/v1/procurement/purchase-orders" && method === "GET") {
          const current = activeUser.tenantId === "t-a" ? worldA : worldB;
          await json(route, {
            items: [
              {
                id: activeUser.tenantId === "t-a" ? "po-a" : "po-b",
                poNumber: current.poNumber,
                projectId: current.project.id,
                supplierId: "sup-1",
                origin: "manual",
                status: "draft",
                currentVersionNo: 1,
                pendingVersionNo: null,
                approvalInstanceId: null,
                issuedAt: null,
                issuedBy: null,
                cancelReason: null,
                rowVersion: 1,
                versions: [
                  {
                    id: "po-v1",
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
                    subtotalAmount: 1000,
                    vatAmount: 0,
                    totalAmount: 1000,
                    baseTotalAmount: 1000,
                    otherChargesAmount: 0,
                    budgetDecision: "within_budget",
                    changeReason: null,
                    approvedBy: null,
                    approvedAt: null,
                    lines: [],
                  },
                ],
              },
            ],
            page: 1,
            pageSize: 25,
            totalCount: 1,
          });
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, userA.email);

    await page.goto("/en/procurement/purchase-orders");
    await expect(page.getByRole("cell", { name: "PO-A-001", exact: true })).toBeVisible();
    await expect(page.getByText("Al Nakheel Complex").first()).toBeVisible();

    // Sign out and sign in as another tenant
    await page.locator('header button[aria-haspopup="menu"]').click();
    await page.getByRole("menuitem", { name: "Sign out" }).click();
    await page.waitForURL(/\/en\/login/);
    await signIn(page, userB.email);

    await page.goto("/en/procurement/purchase-orders");
    await expect(page.getByRole("cell", { name: "PO-B-002", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "PO-A-001", exact: true })).toHaveCount(0);
    await expect(page.getByText("Other Project").first()).toBeVisible();
    await expect(page.getByText("Al Nakheel Complex")).toHaveCount(0);
    await expect
      .poll(() => page.evaluate(() => localStorage.getItem("bonyan_active_project")))
      .toBe(OTHER_PROJECT_ID);
  });
});
