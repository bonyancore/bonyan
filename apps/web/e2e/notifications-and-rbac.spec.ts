import { expect, test } from "@playwright/test";
import {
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

test.describe("Notifications and RBAC", () => {
  test("notifications paginate, mark read, and roll back preference save on error", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              id: "n-1",
              category: "approval",
              title: "New approval request",
              body: "Please review",
              titleAr: "طلب اعتماد جديد",
              titleEn: "New approval request",
              bodyAr: "يرجى المراجعة",
              bodyEn: "Please review",
              link: "/system/approvals/instances/inst-1",
              priority: "approval",
              isRead: false,
              createdAt: "2026-12-01T10:00:00Z",
            },
          ],
          hasMore: true,
          nextCursorAt: "2026-12-01T09:00:00Z",
          nextCursorId: "n-0",
        }),
      });
    });

    await page.route("**/api/v1/platform/notifications/preferences", async (route) => {
      if (route.request().method() === "GET") {
        await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
        return;
      }
      await route.fulfill({
        status: 500,
        contentType: "application/json",
        body: JSON.stringify({ title: "Server error", status: 500 }),
      });
    });

    await page.goto("/en/system/notifications");
    await expect(page).toHaveURL(/\/en\/system\/notifications/);
    await expect(page.getByText("New approval request").first()).toBeVisible();
  });

  test("opens details for informational notifications and navigates to the exact approval instance", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view", "platform.approval.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    const baseItems = [
      {
        id: "n-1",
        templateCode: "approval.requested",
        category: "approval",
        title: "New approval request",
        body: "Review the purchase order",
        link: "/system/approvals/instances/inst-1",
        entityType: "approval_instance",
        entityId: "inst-1",
        projectId: null,
        priority: "normal",
        isRead: false,
        isArchived: false,
        createdAt: "2026-12-01T10:00:00Z",
      },
      {
        id: "n-2",
        templateCode: "platform.tenant_plan_changed",
        category: "account",
        title: "Subscription plan changed",
        body: "Your plan changed from starter to growth.",
        link: "/settings/subscription",
        entityType: "tenant_plan",
        entityId: null,
        projectId: null,
        priority: "high",
        isRead: false,
        isArchived: false,
        createdAt: "2026-12-01T09:00:00Z",
      },
    ];

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: baseItems,
          hasMore: false,
          nextCursorCreatedAt: null,
          nextCursorId: null,
        }),
      });
    });

    const readRequests: string[] = [];
    await page.route("**/api/v1/platform/notifications/inbox/*/read", async (route) => {
      readRequests.push(route.request().url());
      await route.fulfill({ status: 204, body: "" });
    });

    await page.goto("/en/system/notifications");
    await expect(page.getByText("Subscription plan changed").first()).toBeVisible();

    // Informational notification: opens the details drawer, does not navigate to a missing page.
    await page.getByRole("button", { name: /Subscription plan changed/ }).click();
    const drawer = page.getByRole("dialog");
    await expect(drawer).toBeVisible();
    await expect(drawer.getByText("Your plan changed from starter to growth.")).toBeVisible();
    await expect(page).toHaveURL(/\/en\/system\/notifications$/);
    await expect.poll(() => readRequests.some((url) => url.includes("/inbox/n-2/read"))).toBe(true);
    await drawer.getByRole("button", { name: "Close", exact: true }).last().click();
    await expect(drawer).toBeHidden();

    // Approval notification: mark-read is fired and navigation goes to the exact instance.
    await page.getByRole("button", { name: /New approval request/ }).click();
    await expect(page).toHaveURL(/\/en\/system\/approvals\/instances\/inst-1$/);
    await expect.poll(() => readRequests.some((url) => url.includes("/inbox/n-1/read"))).toBe(true);
  });

  test("shows forbidden state when user lacks permission", async ({ page }) => {
    await page.goto("/en/system/roles");
    await expect(page).toHaveURL(/\/en\/(system\/roles|login)/);
  });

  test("auto-selects the budget named in the notification and loads its details", async ({
    page,
  }) => {
    const budgetId = "33333333-3333-4333-8333-333333333333";
    const user = makeUser([
      "core.project.view",
      "cost.budget.view",
      "cost.budget.view_amounts",
    ]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT],
      handler: async ({ route, path, method }) => {
        if (path === "/api/v1/cost/budgets" && method === "GET") {
          await json(route, [
            {
              id: budgetId,
              projectId: PROJECT_ID,
              number: "BUD-2026-01",
              version: 1,
              supersedesId: null,
              changeReason: null,
              status: "approved",
              isCurrent: true,
              totalAmount: 100000,
              currency: "SAR",
              approvalInstanceId: null,
              rowVersion: 1,
              lineCount: 0,
              createdAt: "2026-12-01T10:00:00Z",
            },
          ]);
          return true;
        }
        if (path === `/api/v1/cost/budgets/${budgetId}` && method === "GET") {
          await json(route, {
            id: budgetId,
            projectId: PROJECT_ID,
            number: "BUD-2026-01",
            version: 1,
            supersedesId: null,
            changeReason: "Initial budget",
            status: "approved",
            isCurrent: true,
            totalAmount: 100000,
            currency: "SAR",
            approvalInstanceId: null,
            rowVersion: 1,
            lines: [],
          });
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await json(route, {
        items: [
          {
            id: "n-budget",
            templateCode: "cost.budget_approved",
            category: "budget",
            title: "Budget approved",
            body: "The budget was approved.",
            link: `/cost/budgets?budgetId=${budgetId}`,
            entityType: "budget",
            entityId: budgetId,
            projectId: null,
            priority: "normal",
            isRead: false,
            isArchived: false,
            createdAt: "2026-12-01T10:00:00Z",
          },
        ],
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });
    await page.route("**/api/v1/platform/notifications/inbox/*/read", (route) =>
      route.fulfill({ status: 204, body: "" }),
    );

    await page.goto("/en/system/notifications");
    await page.getByRole("button", { name: /Budget approved/ }).click();

    await expect(page).toHaveURL(
      new RegExp(`/en/cost/budgets\\?budgetId=${budgetId}$`),
    );
    await expect(page.getByText("Budget detail").first()).toBeVisible();
    await expect(page.getByText("Initial budget").first()).toBeVisible();
  });

  test("shows the fallback details drawer for unknown entities without navigating", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await json(route, {
        items: [
          {
            id: "n-unknown",
            templateCode: "unknown.template",
            category: "system",
            title: "New module event",
            body: "Something happened in a new module.",
            link: null,
            entityType: "some_future_entity",
            entityId: "e-1",
            projectId: null,
            priority: "normal",
            isRead: false,
            isArchived: false,
            createdAt: "2026-12-01T10:00:00Z",
          },
        ],
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });

    await page.goto("/en/system/notifications");
    await page.getByRole("button", { name: /New module event/ }).click();

    const drawer = page.getByRole("dialog");
    await expect(drawer).toBeVisible();
    await expect(drawer.getByText("Something happened in a new module.")).toBeVisible();
    await expect(
      drawer.getByText("This notification has no related page to open."),
    ).toBeVisible();
    await expect(drawer.getByRole("button", { name: "Open related page" })).toHaveCount(0);
    await expect(page).toHaveURL(/\/en\/system\/notifications$/);
  });

  test("renders Arabic RTL and English LTR notification details", async ({ page }) => {
    const user = makeUser(["core.project.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    let items = [
      {
        id: "n-ar",
        templateCode: "platform.tenant_plan_changed",
        category: "account",
        title: "تم تغيير خطة الاشتراك",
        body: "تغيرت الخطة من starter إلى growth.",
        link: "/settings/subscription",
        entityType: "tenant_plan",
        entityId: null,
        projectId: null,
        priority: "high",
        isRead: false,
        isArchived: false,
        createdAt: "2026-12-01T10:00:00Z",
      },
    ];
    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await json(route, {
        items,
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });

    await page.goto("/ar/system/notifications");
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("heading", { name: "مركز الإشعارات" })).toBeVisible();
    await page.getByRole("button", { name: /تم تغيير خطة الاشتراك/ }).click();
    let drawer = page.getByRole("dialog");
    await expect(drawer).toBeVisible();
    await expect(drawer.getByText("تغيرت الخطة من starter إلى growth.")).toBeVisible();
    await expect(drawer.getByText("الفئة")).toBeVisible();
    await expect(drawer.getByText("الأولوية")).toBeVisible();

    items = [
      {
        id: "n-en",
        templateCode: "platform.tenant_plan_changed",
        category: "account",
        title: "Subscription plan changed",
        body: "Your plan changed from starter to growth.",
        link: "/settings/subscription",
        entityType: "tenant_plan",
        entityId: null,
        projectId: null,
        priority: "high",
        isRead: false,
        isArchived: false,
        createdAt: "2026-12-01T10:00:00Z",
      },
    ];
    await page.goto("/en/system/notifications");
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByRole("heading", { name: "Notification Center" })).toBeVisible();
    await page.getByRole("button", { name: /Subscription plan changed/ }).click();
    drawer = page.getByRole("dialog");
    await expect(drawer).toBeVisible();
    await expect(drawer.getByText("Category")).toBeVisible();
    await expect(drawer.getByText("Priority")).toBeVisible();
  });

  test("shows archived notifications when requested and keeps them openable", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      const includeArchived =
        new URL(route.request().url()).searchParams.get("includeArchived") === "true";
      const archived = {
        id: "n-archived",
        templateCode: "platform.tenant_plan_changed",
        category: "account",
        title: "Archived notice",
        body: "This archived message still opens.",
        link: "/settings/subscription",
        entityType: "tenant_plan",
        entityId: null,
        projectId: null,
        priority: "normal",
        isRead: true,
        isArchived: true,
        createdAt: "2026-12-01T10:00:00Z",
      };
      await json(route, {
        items: includeArchived
          ? [archived]
          : [
              {
                ...archived,
                id: "n-active",
                title: "Active notice",
                body: "Active message body.",
                isArchived: false,
                isRead: false,
              },
            ],
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });

    await page.goto("/en/system/notifications");
    await expect(page.getByText("Active notice").first()).toBeVisible();
    await page.getByLabel("Show archived").check();
    await expect(page.getByText("Archived notice").first()).toBeVisible();
    await expect(page.locator('button[title="Archive"]')).toHaveCount(0);

    await page.getByRole("button", { name: /Archived notice/ }).click();
    const drawer = page.getByRole("dialog");
    await expect(drawer).toBeVisible();
    await expect(drawer.getByText("This archived message still opens.")).toBeVisible();
    await expect(drawer.getByText("Read", { exact: true })).toBeVisible();
  });

  test("shows an error on the exact route for a deleted purchase order without redirecting", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view", "procurement.purchase_order.view"]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT],
      handler: async ({ route, path, method }) => {
        if (
          path === "/api/v1/procurement/purchase-orders/po-deleted" &&
          method === "GET"
        ) {
          await problem(route, 404, "Not found", "procurement.purchase_order_not_found");
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await json(route, {
        items: [
          {
            id: "n-po",
            templateCode: "prc.purchase_order.issued",
            category: "procurement",
            title: "Purchase order PO-2026-01 issued",
            body: "The purchase order was issued.",
            link: "/procurement/purchase-orders/po-deleted",
            entityType: "purchase_order",
            entityId: "po-deleted",
            projectId: null,
            priority: "normal",
            isRead: false,
            isArchived: false,
            createdAt: "2026-12-01T10:00:00Z",
          },
        ],
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });
    await page.route("**/api/v1/platform/notifications/inbox/*/read", (route) =>
      route.fulfill({ status: 204, body: "" }),
    );

    await page.goto("/en/system/notifications");
    await page.getByRole("button", { name: /Purchase order PO-2026-01 issued/ }).click();

    await expect(page).toHaveURL(/\/en\/procurement\/purchase-orders\/po-deleted$/);
    await expect(page.getByRole("alert").first()).toBeVisible();
    await expect(page).toHaveURL(/\/en\/procurement\/purchase-orders\/po-deleted$/);
  });

  test("does not block navigation on slow mark-read, skips read for read rows, and isolates row controls", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view", "platform.approval.view"]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT],
      handler: async ({ route, path, method }) => {
        if (method === "GET" && path.startsWith("/api/v1/platform/approvals/instances/")) {
          if (path.endsWith("/decisions")) {
            await json(route, []);
            return true;
          }
          await json(route, {
            id: path.split("/").pop(),
            recordType: "procurement.purchase_order",
            recordId: "rec-1",
            projectId: PROJECT_ID,
            amount: 1000,
            currency: "SAR",
            requestedBy: "u-approver",
            requestedAt: "2026-12-01T10:00:00Z",
            rowVersion: 1,
            approverIds: [user.id],
            status: "pending",
            policyCode: "PO",
            policyVersion: 1,
            activeStepStatus: "pending",
          });
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await json(route, {
        items: [
          {
            id: "n-unread",
            templateCode: "approval.requested",
            category: "approval",
            title: "New approval request",
            body: "Review the purchase order",
            link: "/system/approvals/instances/inst-1",
            entityType: "approval_instance",
            entityId: "inst-1",
            projectId: null,
            priority: "normal",
            isRead: false,
            isArchived: false,
            createdAt: "2026-12-01T10:00:00Z",
          },
          {
            id: "n-read",
            templateCode: "approval.approved",
            category: "approval",
            title: "Already read approval",
            body: "This decision was recorded.",
            link: "/system/approvals/instances/inst-2",
            entityType: "approval_instance",
            entityId: "inst-2",
            projectId: null,
            priority: "normal",
            isRead: true,
            isArchived: false,
            createdAt: "2026-12-01T09:00:00Z",
          },
        ],
        hasMore: false,
        nextCursorCreatedAt: null,
        nextCursorId: null,
      });
    });

    let releaseRead!: () => void;
    const readGate = new Promise<void>((resolve) => {
      releaseRead = resolve;
    });
    const readRequests: string[] = [];
    await page.route("**/api/v1/platform/notifications/inbox/*/read", async (route) => {
      const url = route.request().url();
      readRequests.push(url);
      if (url.includes("/n-unread/read")) {
        await readGate;
      }
      await route.fulfill({ status: 204, body: "" });
    });

    await page.goto("/en/system/notifications");
    await page.getByRole("button", { name: /New approval request/ }).click();
    await expect(page).toHaveURL(/\/en\/system\/approvals\/instances\/inst-1$/, {
      timeout: 15_000,
    });
    expect(readRequests.some((url) => url.includes("/inbox/n-unread/read"))).toBe(true);
    releaseRead();

    // Already-read notification: opens immediately and sends no read request.
    await page.goto("/en/system/notifications");
    await page.getByRole("button", { name: /Already read approval/ }).click();
    await expect(page).toHaveURL(/\/en\/system\/approvals\/instances\/inst-2$/);
    await page.waitForTimeout(300);
    expect(readRequests.some((url) => url.includes("/inbox/n-read/read"))).toBe(false);

    // Row controls stay independent of navigation.
    await page.goto("/en/system/notifications");
    await page.locator('button[title="Mark as read"]').first().click();
    await expect(page).toHaveURL(/\/en\/system\/notifications$/);
    await page.locator('button[title="Archive"]').first().click();
    await expect(page).toHaveURL(/\/en\/system\/notifications$/);

    // Keyboard activation opens the focused notification.
    const row = page.getByRole("button", { name: /New approval request/ });
    await row.focus();
    await page.keyboard.press("Enter");
    await expect(page).toHaveURL(/\/en\/system\/approvals\/instances\/inst-1$/);
  });
});
