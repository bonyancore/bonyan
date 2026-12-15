import { expect, test, type Page } from "@playwright/test";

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

test("live money loop", async ({ browser }) => {
  test.setTimeout(540_000);
  const adminContext = await browser.newContext();
  const adminPage = await adminContext.newPage();
  await adminPage.addInitScript((pid) => {
    try { localStorage.setItem("bonyan_active_project", pid); } catch {}
  }, PROJECT_ID);

  await signIn(adminPage, ADMIN_EMAIL);

  await adminPage.goto("/en/procurement/purchase-orders");
  await adminPage.getByRole("heading", { name: "Purchase Orders" }).waitFor({ timeout: 30_000 });
  await adminPage.waitForTimeout(1500);
  await adminPage.getByRole("button", { name: "New purchase order" }).click();
  await adminPage.getByRole("heading", { name: "Create purchase order" }).waitFor({ timeout: 30_000 });
  await adminPage.waitForTimeout(1500);
  await adminPage.locator("#po-supplier").selectOption({ index: 1 });
  await adminPage.locator('select[id$="-wp"]').selectOption({ index: 1 });
  await adminPage.locator('select[id$="-cc"]').selectOption({ index: 1 });
  await adminPage.locator('select[id$="-unit"]').selectOption({ index: 1 });
  await adminPage.locator('[id$="-desc"]').fill("Live money loop cement");
  await adminPage.locator('[id$="-qty"]').fill("10");
  await adminPage.locator('[id$="-price"]').fill("100");
  await adminPage.locator('input[id^="line-"][id$="-vat"]').fill("15");
  await adminPage.getByRole("button", { name: "Create", exact: true }).click();
  await adminPage.waitForURL(/\/en\/procurement\/purchase-orders\/[0-9a-f-]{36}/, { timeout: 30_000 });
  const poMatch = adminPage.url().match(/\/purchase-orders\/([0-9a-f-]{36})/);
  if (!poMatch) throw new Error("no po id");
  const poId = poMatch[1];

  await adminPage.goto(`/en/procurement/purchase-orders/${poId}`);
  await adminPage.waitForTimeout(2000);
  const submitRespPromise = adminPage.waitForResponse(
    (r) => r.url().includes(`/procurement/purchase-orders/${poId}/submit`) && r.request().method() === "POST",
    { timeout: 30_000 },
  );
  await adminPage.getByRole("button", { name: "Submit", exact: true }).click();
  const submitResp = await submitRespPromise;
  const submitted = (await submitResp.json()) as { approvalInstanceId?: string | null };
  let approvalId = submitted.approvalInstanceId;
  if (!approvalId) {
    const detail = (await adminPage.evaluate(async (id) => {
      const token = (window as unknown as { __ACCESS_TOKEN__?: string }).__ACCESS_TOKEN__;
      const res = await fetch(`http://localhost:5045/api/v1/procurement/purchase-orders/${id}`, {
        headers: token ? { Authorization: `Bearer ${token}` } : {},
      });
      return res.json();
    }, poId)) as { approvalInstanceId?: string | null };
    approvalId = detail.approvalInstanceId;
  }
  if (!approvalId) throw new Error("no approval instance");

  const approverContext = await browser.newContext();
  const approverPage = await approverContext.newPage();
  await signIn(approverPage, APPROVER_EMAIL);
  await approverPage.goto(`/en/system/approvals/instances/${approvalId}`);
  await approverPage.waitForTimeout(2000);
  await approverPage.getByRole("button", { name: /^approve$/i }).click();
  await approverPage.waitForTimeout(5000);
  await approverContext.close();

  await adminPage.goto(`/en/procurement/purchase-orders/${poId}`);
  await adminPage.waitForTimeout(2000);
  for (let i = 0; i < 10 && (await adminPage.getByText("Pending approval").first().isVisible().catch(() => false)); i++) {
    await adminPage.waitForTimeout(5000);
    await adminPage.reload();
    await adminPage.waitForTimeout(2000);
  }
  await adminPage.getByRole("button", { name: "Issue", exact: true }).click();
  await adminPage.waitForTimeout(5000);
  for (let i = 0; i < 10 && !(await adminPage.getByText("Issued").first().isVisible().catch(() => false)); i++) {
    await adminPage.waitForTimeout(3000);
    await adminPage.reload();
    await adminPage.waitForTimeout(2000);
  }

  await adminPage.goto("/en/procurement/goods-receipts");
  await adminPage.getByRole("heading", { name: "Goods Receipts" }).waitFor({ timeout: 30_000 });
  await adminPage.waitForTimeout(1500);

  await adminPage.goto("/en/procurement/supplier-invoices");
  await adminPage.getByRole("heading", { name: "Supplier Invoices" }).waitFor({ timeout: 30_000 });

  await adminPage.goto("/en/procurement/payment-batches");
  await adminPage.getByRole("heading", { name: "Payment Batches" }).waitFor({ timeout: 30_000 });

  await adminContext.close();
});