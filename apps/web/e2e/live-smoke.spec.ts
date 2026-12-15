import { expect, test, type Page } from "@playwright/test";

/**
 * Live-backend smoke test for the procurement lifecycle.
 *
 * This spec does not mock the API. It runs only when LIVE_BACKEND=1 is set,
 * because it needs the real API, database, worker and dev server.
 *
 * Run with:
 *   LIVE_BACKEND=1 npx playwright test e2e/live-smoke.spec.ts
 */
const LIVE = process.env.LIVE_BACKEND === "1";
const PROJECT_ID = "01a25d54-5e9c-7c4c-bf68-ca74aab7f72e";
const ADMIN_EMAIL = "admin@example.com";
const APPROVER_EMAIL = "approver@example.com";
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

async function createPurchaseOrder(page: Page): Promise<string> {
  await page.goto("/en/procurement/purchase-orders");
  await page.getByRole("heading", { name: "Purchase Orders" }).waitFor({ timeout: 30_000 });
  await page.waitForTimeout(1500);

  await page.getByRole("button", { name: "New purchase order" }).click();
  await page.getByRole("heading", { name: "Create purchase order" }).waitFor({ timeout: 30_000 });
  await page.waitForTimeout(1500);

  const supplier = page.locator("#po-supplier");
  await supplier.selectOption({ index: 1 });

  const workPackage = page.locator('select[id$="-wp"]');
  await workPackage.selectOption({ index: 1 });
  const costCode = page.locator('select[id$="-cc"]');
  await costCode.selectOption({ index: 1 });
  const unit = page.locator('select[id$="-unit"]');
  await unit.selectOption({ index: 1 });

  await page.locator('[id$="-desc"]').fill("Live smoke cement bags");
  await page.locator('[id$="-qty"]').fill("10");
  await page.locator('[id$="-price"]').fill("100");
  await page.locator('input[id^="line-"][id$="-vat"]').fill("15");

  const createButton = page.getByRole("button", { name: "Create", exact: true });
  await expect(createButton).toBeEnabled({ timeout: 10_000 });
  await createButton.click();

  await page.waitForURL(/\/en\/procurement\/purchase-orders\/[0-9a-f-]{36}/, { timeout: 30_000 });
  const match = page.url().match(/\/purchase-orders\/([0-9a-f-]{36})/);
  if (!match) throw new Error("Could not read purchase order id from URL");
  return match[1];
}

test("live purchase-order lifecycle", async ({ browser }) => {
  test.setTimeout(180_000);

  const adminContext = await browser.newContext();
  const adminPage = await adminContext.newPage();
  await adminPage.addInitScript((pid) => {
    try {
      localStorage.setItem("bonyan_active_project", pid);
    } catch {
      // ignore
    }
  }, PROJECT_ID);

  await signIn(adminPage, ADMIN_EMAIL);
  const orderId = await createPurchaseOrder(adminPage);

  // Submit. Capture the submit response so we can read the approval instance id.
  await adminPage.goto(`/en/procurement/purchase-orders/${orderId}`);
  await adminPage.waitForTimeout(2000);
  const submitResponsePromise = adminPage.waitForResponse(
    (response) =>
      response.url().includes(`/procurement/purchase-orders/${orderId}/submit`) &&
      response.request().method() === "POST",
    { timeout: 30_000 },
  );
  await adminPage.getByRole("button", { name: "Submit", exact: true }).click();
  const submitResponse = await submitResponsePromise;
  const submitted = (await submitResponse.json()) as {
    approvalInstanceId?: string | null;
  };
  let approvalId = submitted.approvalInstanceId;

  if (!approvalId) {
    // Fall back to the detail endpoint if the submit response omits it.
    const detail = (await adminPage.evaluate(async (id) => {
      const token = (window as unknown as { __ACCESS_TOKEN__?: string }).__ACCESS_TOKEN__;
      const res = await fetch(`http://localhost:5045/api/v1/procurement/purchase-orders/${id}`, {
        headers: token ? { Authorization: `Bearer ${token}` } : {},
      });
      return res.json();
    }, orderId)) as { approvalInstanceId?: string | null };
    approvalId = detail.approvalInstanceId;
  }
  if (!approvalId) throw new Error("Submit did not create an approval instance");

  // Approve as the approver user.
  const approverContext = await browser.newContext();
  const approverPage = await approverContext.newPage();
  await signIn(approverPage, APPROVER_EMAIL);
  await approverPage.goto(`/en/system/approvals/instances/${approvalId}`);
  await approverPage.waitForTimeout(2000);
  await approverPage.getByRole("button", { name: /^approve$/i }).click();
  await approverPage.waitForTimeout(3000);
  const approverAlerts = await approverPage.locator('[role="alert"]').allTextContents();
  console.log("Approver alerts:", approverAlerts);
  await approverPage.waitForTimeout(8000);
  await approverContext.close();

  // Issue and cancel as admin.
  await adminPage.goto(`/en/procurement/purchase-orders/${orderId}`);
  await adminPage.waitForTimeout(2000);
  // Reload once if the worker has not applied the approval yet.
  for (let i = 0; i < 10 && (await adminPage.getByText("Pending approval").first().isVisible()); i++) {
    await adminPage.waitForTimeout(5000);
    await adminPage.reload();
    await adminPage.waitForTimeout(2000);
  }
  await adminPage.getByRole("button", { name: "Issue", exact: true }).click();
  await adminPage.waitForTimeout(3000);

  await adminPage.getByRole("button", { name: "Cancel order", exact: true }).click();
  await adminPage.locator("#cancel-reason").fill("Live smoke cancellation");
  await adminPage.getByRole("button", { name: "Confirm cancel", exact: true }).click();
  await adminPage.waitForTimeout(3000);

  await expect(adminPage.getByText("Cancelled")).toBeVisible({ timeout: 10_000 });

  await adminContext.close();
});
