import { expect, test, type Page } from "@playwright/test";

/**
 * Site Requests — the Money Loop entry point.
 *
 * The API is mocked at the network boundary so this runs against the real
 * Next.js app (routing, guards, i18n, React Query) without a live backend.
 */

const PROJECT_ID = "11111111-1111-1111-1111-111111111111";
const REQUEST_ID = "22222222-2222-2222-2222-222222222222";

const PERMISSIONS = [
  "core.project.view",
  "planning.site_request.view",
  "planning.site_request.create",
  "planning.site_request.confirm",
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

const siteRequest = (overrides: Record<string, unknown> = {}) => ({
  id: REQUEST_ID,
  requestNo: "SR-0087",
  projectId: PROJECT_ID,
  workPackageId: "wp-1",
  activityId: null,
  zoneId: null,
  clientRequestId: "client-1",
  requestedBy: "u-pm",
  confirmedBy: null,
  neededByDate: "2026-12-20",
  requestType: "material",
  priority: "urgent",
  currency: "SAR",
  status: "submitted",
  decisionNote: null,
  notes: null,
  lines: [
    {
      id: "line-1",
      lineNo: 1,
      costCodeId: "cc-1",
      materialId: null,
      itemDescription: "Cement bags",
      quantity: 10,
      unitCode: "bag",
      neededByDate: "2026-12-20",
      estimatedUnitPrice: 55,
    },
  ],
  rowVersion: 3,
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
            moduleCode: "planning",
            sectionCode: "site",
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

async function mockSiteRequests(page: Page, list: unknown[]) {
  await page.route("**/api/v1/core/projects**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ items: [PROJECT], nextCursor: null }),
    });
  });

  // Playwright matches the most recently registered route first, so the broad
  // collection pattern has to go in before the narrower ones or it swallows them.
  await page.route("**/api/v1/planning/site-requests**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(list),
    });
  });

  await page.route("**/api/v1/planning/site-requests/queue**", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(list),
    });
  });

  await page.route(`**/api/v1/planning/site-requests/${REQUEST_ID}`, async (route) => {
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
  // Fill only once the form is hydrated: the submit button stays disabled until
  // React has the values, and clicking early silently does nothing.
  const password = page.locator("#login-password");
  const submit = page.locator('button[type="submit"]');

  // Retry the fill until React has hydrated and the button actually enables.
  // Filling a server-rendered input before hydration leaves the form state empty,
  // so the click is a no-op and the test hangs on the login page.
  await expect(async () => {
    await email.fill("pm@bonyan.test");
    await password.fill("Secret123!");
    await expect(submit).toBeEnabled({ timeout: 1_000 });
  }).toPass({ timeout: 15_000 });

  await submit.click();
  // Wait for the app shell, not just any /en URL: /en/login matches too.
  await page.waitForURL((url) => !url.pathname.includes("/login"));
}

test.describe("Site requests", () => {
  test("lists requests and opens the detail", async ({ page }) => {
    await mockAuth(page);
    await mockSiteRequests(page, [siteRequest()]);
    await signIn(page);

    await page.goto("/en/site/requests");
    await expect(page).toHaveURL(/\/en\/site\/requests/);
    await expect(page.getByRole("heading", { name: "Site Requests" })).toBeVisible();
    await expect(page.getByRole("cell", { name: "SR-0087", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "Material", exact: true })).toBeVisible();
    await expect(page.getByRole("cell", { name: "Urgent", exact: true })).toBeVisible();

    await page.getByRole("cell", { name: "SR-0087", exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/en/site/requests/${REQUEST_ID}`));
    await expect(page.getByRole("cell", { name: "Cement bags" })).toBeVisible();
    await expect(page.getByRole("button", { name: /Confirm/ })).toBeVisible();
  });

  test("renders the empty state when nothing is pending", async ({ page }) => {
    await mockAuth(page);
    await mockSiteRequests(page, []);
    await signIn(page);

    await page.goto("/en/site/requests");
    await expect(page.getByText("No site requests yet")).toBeVisible();
  });

  test("renders the site landing page with a link to requests", async ({ page }) => {
    await mockAuth(page);
    await mockSiteRequests(page, []);
    await signIn(page);

    await page.goto("/en/site");
    await expect(page.getByRole("heading", { name: "Site", exact: true })).toBeVisible();
    await page.getByRole("link", { name: /Site Requests/ }).click();
    await expect(page).toHaveURL(/\/en\/site\/requests/);
  });

  test("renders in Arabic with RTL direction", async ({ page }) => {
    await mockAuth(page);
    await mockSiteRequests(page, [siteRequest()]);
    await signIn(page, "ar");

    await page.goto("/ar/site/requests");
    await expect(page.getByRole("cell", { name: "SR-0087", exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByRole("cell", { name: "مواد", exact: true })).toBeVisible();
  });
});
