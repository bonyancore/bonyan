import { expect, test } from "@playwright/test";

test.describe("Visual regression - Site Ledger", () => {
  test("login page - desktop LTR", async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/en/login");
    await expect(page).toHaveURL(/\/en\/login/);
    await page.waitForLoadState("networkidle");
    await page.screenshot({ path: "test-results/vr-login-en-desktop.png", fullPage: true });
  });

  test("login page - desktop RTL", async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto("/ar/login");
    await expect(page).toHaveURL(/\/ar\/login/);
    await page.waitForLoadState("networkidle");
    await page.screenshot({ path: "test-results/vr-login-ar-desktop.png", fullPage: true });
  });

  test("login page - mobile LTR", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/en/login");
    await expect(page).toHaveURL(/\/en\/login/);
    await page.waitForLoadState("networkidle");
    await page.screenshot({ path: "test-results/vr-login-en-mobile.png", fullPage: true });
  });

  test("login page - mobile RTL", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/ar/login");
    await expect(page).toHaveURL(/\/ar\/login/);
    await page.waitForLoadState("networkidle");
    await page.screenshot({ path: "test-results/vr-login-ar-mobile.png", fullPage: true });
  });

  test("mobile RTL: login form stays usable on narrow viewport", async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto("/ar/login");
    await page.waitForLoadState("networkidle");
    const email = page.locator("#login-email");
    await expect(email).toBeVisible();
    await email.fill("pm@bonyan.test");
    const password = page.locator("#login-password");
    await expect(password).toBeVisible();
    await password.fill("Secret123!");
    await expect(page.locator('button[type="submit"]')).toBeEnabled();
    await page.screenshot({ path: "test-results/vr-mobile-rtl-form.png", fullPage: true });
  });
});