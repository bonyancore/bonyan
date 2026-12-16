import { expect, test, type Page } from "@playwright/test";

/**
 * Live-backend E2E verification for Phases 1–4.
 *
 * Run with:
 *   LIVE_BACKEND=1 pnpm --dir apps/web exec playwright test e2e/live-phases-1-4.spec.ts
 */

const LIVE = process.env.LIVE_BACKEND === "1";
const PROJECT_ID = "01a25d54-5e9c-7c4c-bf68-ca74aab7f72e";
const ADMIN_EMAIL = "admin@example.com";
const PASSWORD = "YourPassword123!";

test.skip(!LIVE, "Set LIVE_BACKEND=1 to run against the real backend");

async function signIn(page: Page, email: string) {
  await page.goto("/en/login");
  const emailInput = page.locator("#login-email");
  await emailInput.waitFor({ state: "visible" });
  const passwordInput = page.locator("#login-password");
  const submit = page.locator('button[type="submit"]');
  await expect(async () => {
    await emailInput.fill(email);
    await passwordInput.fill(PASSWORD);
    await expect(submit).toBeEnabled({ timeout: 1_000 });
  }).toPass({ timeout: 15_000 });
  await submit.click();
  await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });
}

test("live phases 1-4 smoke verification", async ({ browser }) => {
  test.setTimeout(180_000);
  const context = await browser.newContext();
  const page = await context.newPage();
  await page.addInitScript((pid) => {
    try {
      localStorage.setItem("bonyan_active_project", pid);
    } catch {}
  }, PROJECT_ID);

  await signIn(page, ADMIN_EMAIL);

  const routes = [
    // Phase 1
    "/en/procurement/rfqs",
    "/en/procurement/purchase-requests/new",
    "/en/procurement/purchase-orders",
    // Phase 2
    "/en/cost/budgets",
    "/en/cost/ledger",
    "/en/cost/periods",
    "/en/cost/earned-value",
    // Phase 3
    "/en/cash/receivables",
    "/en/cash/payables",
    "/en/cash/forecast",
    // Phase 4
    "/en/site",
    "/en/site/daily-reports",
    "/en/site/progress",
    "/en/site/schedule",
  ];

  for (const route of routes) {
    await page.goto(route);
    await page.getByRole("heading").first().waitFor({ timeout: 30_000 });
  }

  await context.close();
});
