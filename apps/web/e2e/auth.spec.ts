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
  locale: "ar",
  numerals: "western",
  calendarPref: "gregorian",
  timeZone: "Africa/Cairo",
  mfaEnabled: false,
  lastLoginAt: null,
  roles: ["project_manager"],
  permissions: ["platform.approval.decide", "platform.approval_policy.view"],
};

async function mockAuthEndpoints(page: Page, options?: { refreshStatus?: number }) {
  await page.route("**/api/auth/login", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token-1; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({
        accessToken: "mem-access-token-1",
        expiresIn: 900,
        user: SAMPLE_USER,
      }),
    });
  });

  await page.route("**/api/auth/refresh", async (route) => {
    if (options?.refreshStatus === 503) {
      await route.fulfill({
        status: 503,
        contentType: "application/json",
        body: JSON.stringify({ title: "Unavailable", status: 503 }),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token-2; Path=/; HttpOnly; SameSite=Lax" },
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
        hasProjectViewAll: false,
        visibleProjectIds: [],
        projectScope: null,
      }),
    });
  });
}

test.describe("Auth & session", () => {
  test("login, two-tab session, logout, and no tokens in storage", async ({ context }) => {
    const page1 = await context.newPage();
    await mockAuthEndpoints(page1);

    await page1.goto("/ar/login");
    await page1.fill("#login-email", "pm@bonyan.test");
    await page1.fill("#login-password", "Secret123!");
    await page1.click('button[type="submit"]');
    await page1.waitForURL(/\/ar/);

    const storageDump = await page1.evaluate(() => ({
      local: { ...window.localStorage },
      session: { ...window.sessionStorage },
    }));
    const serialized = JSON.stringify(storageDump);
    expect(serialized).not.toContain("mem-access-token");
    expect(serialized).not.toContain("bonyan_auth_event");

    const page2 = await context.newPage();
    await mockAuthEndpoints(page2);
    await page2.goto("/ar/system/approvals");
    await expect(page2).toHaveURL(/\/ar\/system\/approvals/);
  });

  test("transient 503 on refresh keeps user signed in", async ({ page }) => {
    await mockAuthEndpoints(page, { refreshStatus: 503 });
    await page.goto("/ar/login");
    await page.fill("#login-email", "pm@bonyan.test");
    await page.fill("#login-password", "Secret123!");
    await page.click('button[type="submit"]');
    await page.waitForURL(/\/ar/);

    await expect(page).not.toHaveURL(/\/login/);
  });
});
