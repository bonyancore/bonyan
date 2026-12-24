import { expect, type Page, type Route } from "@playwright/test";

/**
 * Shared network-boundary mocks and session helpers for the Phase 9
 * cross-module journey and authorization specs.
 */

export const PROJECT_ID = "11111111-1111-1111-1111-111111111111";
export const OTHER_PROJECT_ID = "22222222-2222-2222-2222-222222222222";
export const BASE_URL = process.env.PLAYWRIGHT_BASE_URL ?? "http://localhost:3000";

export interface MockUser {
  id: string;
  tenantId: string;
  email: string;
  fullNameAr: string;
  fullNameEn: string;
  phone: null;
  jobTitle: null;
  status: string;
  locale: string;
  numerals: string;
  calendarPref: string;
  timeZone: string;
  mfaEnabled: boolean;
  lastLoginAt: null;
  roles: string[];
  permissions: string[];
}

export const makeUser = (permissions: string[], overrides: Partial<MockUser> = {}): MockUser => ({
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
  permissions,
  ...overrides,
});

export interface MockProject {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  projectType: string;
  contractCurrency: string;
  status: string;
  plannedStartDate: string | null;
  plannedEndDate: string | null;
}

export const PROJECT: MockProject = {
  id: PROJECT_ID,
  code: "NKH-B3",
  nameAr: "مجمع النخيل",
  nameEn: "Al Nakheel Complex",
  projectType: "building",
  contractCurrency: "SAR",
  status: "active",
  plannedStartDate: "2026-01-01",
  plannedEndDate: "2026-12-31",
};

export const OTHER_PROJECT: MockProject = {
  id: OTHER_PROJECT_ID,
  code: "OTH-9",
  nameAr: "مشروع آخر",
  nameEn: "Other Project",
  projectType: "building",
  contractCurrency: "SAR",
  status: "active",
  plannedStartDate: "2026-02-01",
  plannedEndDate: "2026-11-30",
};

type Resolvable<T> = T | (() => T);

const resolve = <T,>(value: Resolvable<T>): T =>
  typeof value === "function" ? (value as () => T)() : value;

export async function json(
  route: Route,
  body: unknown,
  status = 200,
  headers: Record<string, string> = {},
) {
  await route.fulfill({
    status,
    contentType: "application/json",
    headers,
    body: body === undefined ? "" : JSON.stringify(body),
  });
}

export async function problem(route: Route, status: number, title = "Error", code?: string) {
  await route.fulfill({
    status,
    contentType: "application/problem+json",
    body: JSON.stringify({ title, status, ...(code ? { code } : {}) }),
  });
}

export const delay = (ms: number) => new Promise((done) => setTimeout(done, ms));

export const asRecord = (value: unknown): Record<string, unknown> =>
  value && typeof value === "object" ? (value as Record<string, unknown>) : {};

export interface MockSessionOptions {
  user: MockUser;
  refreshStatus?: number;
  userForEmail?: (email: string) => MockUser | null;
}

export async function mockSession(page: Page, options: MockSessionOptions) {
  let current = options.user;
  await page.route("**/api/auth/login", async (route) => {
    let email = "";
    try {
      email = String(asRecord(route.request().postDataJSON()).email ?? "");
    } catch {
      email = "";
    }
    const next = options.userForEmail ? options.userForEmail(email) : options.user;
    if (!next) {
      await problem(route, 401, "Invalid credentials");
      return;
    }
    current = next;
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: current }),
    });
  });
  await page.route("**/api/auth/refresh", async (route) => {
    if (options.refreshStatus) {
      await problem(route, options.refreshStatus, "Unauthorized");
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
      body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: current }),
    });
  });
  await page.route("**/api/auth/logout", async (route) => {
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      headers: { "Set-Cookie": "bonyan_rt=; Path=/; Max-Age=0" },
      body: JSON.stringify({ ok: true }),
    });
  });
}

export interface ApiRequestContext {
  route: Route;
  url: URL;
  path: string;
  method: string;
  body: unknown;
}

export interface MockApiOptions {
  user: Resolvable<MockUser>;
  projects?: Resolvable<MockProject[]>;
  hasProjectViewAll?: boolean;
  visibleProjectIds?: Resolvable<string[]>;
  modules?: string[];
  handler?: (ctx: ApiRequestContext) => boolean | Promise<boolean> | void | Promise<void>;
}

const ALL_MODULES = ["core", "procurement", "contracts", "cash", "reporting", "cost", "planning"];

export async function mockApi(page: Page, options: MockApiOptions) {
  await page.route("**/api/v1/**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname;
    const method = request.method();
    let body: unknown = null;
    try {
      body = request.postDataJSON();
    } catch {
      body = null;
    }
    const ctx: ApiRequestContext = { route, url, path, method, body };

    const user = resolve(options.user);
    const projects = options.projects ? resolve(options.projects) : [PROJECT];

    if (path === "/api/v1/platform/me/permissions") {
      const visible = options.visibleProjectIds
        ? resolve(options.visibleProjectIds)
        : projects.map((project) => project.id);
      await json(route, {
        userId: user.id,
        tenantId: user.tenantId,
        projectId: url.searchParams.get("projectId") ?? projects[0]?.id ?? null,
        roles: user.roles,
        permissions: user.permissions,
        hasProjectViewAll: options.hasProjectViewAll ?? true,
        visibleProjectIds: visible,
        projectScope: null,
      });
      return;
    }
    if (path === "/api/v1/platform/entitlements/me") {
      await json(route, {
        tenantId: user.tenantId,
        planCode: "growth",
        version: 1,
        evaluatedOn: "2026-12-20",
        sections: [],
        modules: (options.modules ?? ALL_MODULES).map((code) => ({
          code,
          status: "active",
          moduleCode: code,
          sectionCode: code,
          kind: "Module",
          storedStatus: "Active",
          effectiveStatus: "Active",
          source: "Plan",
          planCode: "growth",
          startsOn: null,
          endsOn: null,
          features: [],
          limits: {},
        })),
      });
      return;
    }
    if (path.endsWith("/notifications/inbox/unread-count")) {
      await json(route, { count: 0 });
      return;
    }
    if (path.includes("/platform/notifications")) {
      await json(route, { items: [], hasMore: false, nextCursorCreatedAt: null, nextCursorId: null });
      return;
    }
    if (path === "/api/v1/platform/users") {
      await json(route, []);
      return;
    }
    if (path === "/api/v1/core/projects" && method === "GET") {
      await json(route, {
        items: projects,
        page: 1,
        pageSize: 20,
        totalCount: projects.length,
        nextCursor: null,
      });
      return;
    }

    const handled = await options.handler?.(ctx);
    if (handled) {
      return;
    }
    await problem(route, 404, `Unmocked ${method} ${path}`);
  });
}

export async function installActiveProject(page: Page, projectId: string) {
  await page.addInitScript((pid) => {
    localStorage.setItem("bonyan_active_project", pid);
  }, projectId);
}

export async function signIn(page: Page, email: string, locale: "en" | "ar" = "en") {
  await page.goto(`/${locale}/login`);
  const emailInput = page.locator("#login-email");
  await emailInput.waitFor({ state: "visible" });
  const passwordInput = page.locator("#login-password");
  const submit = page.locator('button[type="submit"]');
  await expect(async () => {
    await emailInput.fill(email);
    await passwordInput.fill("Password123!");
    await expect(submit).toBeEnabled({ timeout: 1_000 });
  }).toPass({ timeout: 15_000 });
  await submit.click();
  await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });
}

/** Confirms a Radix confirmation dialog if clicking an action opens one. */
export async function maybeConfirm(page: Page, name: string) {
  const dialog = page.getByRole("dialog");
  try {
    await dialog.waitFor({ state: "visible", timeout: 800 });
  } catch {
    return;
  }
  await dialog.getByRole("button", { name, exact: true }).click();
}
