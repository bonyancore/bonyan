import { expect, test, type Page } from "@playwright/test";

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
  permissions: [
    "core.project.view",
    "core.project.create",
    "core.project.manage",
    "core.zone.view",
    "core.zone.manage",
    "core.template.view",
    "core.template.apply",
    "core.work_package.view",
    "core.work_package.manage",
    "core.cost_code.view",
    "core.cost_code.manage",
    "core.unit.view",
    "core.unit.manage",
  ],
};

const PROJECT_ID = "11111111-1111-1111-1111-111111111111";

async function mockAuthEndpoints(page: Page) {
  await page.route("**/api/auth/login", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({
        accessToken: "mem-access-token-1",
        expiresIn: 900,
        user: SAMPLE_USER,
      }),
    });
  });

  await page.route("**/api/auth/refresh", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({
        accessToken: "mem-access-token-2",
        expiresIn: 900,
        user: SAMPLE_USER,
      }),
    });
  });

  await page.route("**/api/auth/logout", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ ok: true, revoked: true }),
    });
  });

  await page.route("**/api/v1/platform/me/permissions**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        userId: SAMPLE_USER.id,
        tenantId: SAMPLE_USER.tenantId,
        projectId: null,
        roles: SAMPLE_USER.roles,
        permissions: SAMPLE_USER.permissions,
        hasProjectViewAll: true,
        visibleProjectIds: [PROJECT_ID],
        projectScope: null,
      }),
    });
  });
}

async function mockCoreEndpoints(page: Page) {
  await page.route("**/api/v1/core/projects", async (route) => {
    if (route.request().method() === "POST") {
      await route.fulfill({
        status: 201,
        contentType: "application/json",
        body: JSON.stringify({ id: PROJECT_ID, nameAr: "مشروع", nameEn: "Project", status: "active" }),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([{ id: PROJECT_ID, nameAr: "مشروع", nameEn: "Project", status: "active" }]),
    });
  });

  await page.route(`**/api/v1/core/projects/${PROJECT_ID}**`, async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ id: PROJECT_ID, nameAr: "مشروع", nameEn: "Project", status: "active" }),
    });
  });

  await page.route(`**/api/v1/core/projects/${PROJECT_ID}/setup**`, async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([
        { stepKey: "zones", status: "pending", completedAt: null },
        { stepKey: "work_packages", status: "pending", completedAt: null },
      ]),
    });
  });

  await page.route(`**/api/v1/core/projects/${PROJECT_ID}/readiness**`, async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ canActivate: false, hasBlockers: true, checks: [] }),
    });
  });

  await page.route("**/api/v1/core/zones**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([]),
    });
  });

  await page.route("**/api/v1/core/work-packages**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [], nextCursor: null }),
    });
  });

  await page.route("**/api/v1/core/trades**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([]),
    });
  });

  await page.route("**/api/v1/core/trade-templates**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([]),
    });
  });

  await page.route("**/api/v1/core/cost-codes**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([]),
    });
  });

  await page.route("**/api/v1/core/units**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([]),
    });
  });
}

test.describe("Project onboarding", () => {
  test("login and navigate onboarding pages", async ({ page }) => {
    await mockAuthEndpoints(page);
    await mockCoreEndpoints(page);

    await page.goto("/en/login");
    await page.fill("#login-email", "pm@bonyan.test");
    await page.fill("#login-password", "Secret123!");
    await page.click('button[type="submit"]');
    await page.waitForURL(/\/en/);

    await page.goto(`/en/projects/${PROJECT_ID}/setup`);
    await expect(page).toHaveURL(new RegExp(`/en/projects/${PROJECT_ID}/setup`));

    await page.goto(`/en/projects/${PROJECT_ID}/zones`);
    await expect(page).toHaveURL(new RegExp(`/en/projects/${PROJECT_ID}/zones`));

    await page.goto(`/en/projects/${PROJECT_ID}/work-packages`);
    await expect(page).toHaveURL(new RegExp(`/en/projects/${PROJECT_ID}/work-packages`));

    await page.goto("/en/cost-codes");
    await expect(page).toHaveURL(/\/en\/cost-codes/);

    await page.goto("/en/units");
    await expect(page).toHaveURL(/\/en\/units/);
  });
});
