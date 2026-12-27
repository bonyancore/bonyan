import { expect, test, type Page } from "@playwright/test";

/**
 * Live-backend verification of actionable notifications.
 *
 * This spec does not mock the API. It runs only when LIVE_BACKEND=1 is set and needs a seeded
 * backend, PostgreSQL, the worker and the dev server.
 *
 * Run with:
 *   LIVE_BACKEND=1 pnpm exec playwright test e2e/live-notifications.spec.ts --workers=1
 *
 * Defaults match the golden tenant seed and its notification rows. Set LIVE_OTHER_PROJECT_ID to
 * a second project the notification recipient can access so project switching is exercised.
 */
const LIVE = process.env.LIVE_BACKEND === "1";
const API_URL = process.env.LIVE_API_URL ?? "http://localhost:5045";
const EMAIL = process.env.LIVE_NOTIFICATION_EMAIL ?? "owner_executive@golden.test";
const PASSWORD = process.env.LIVE_NOTIFICATION_PASSWORD ?? "GoldenPass123!";
const TARGET_PROJECT_ID =
  process.env.LIVE_TARGET_PROJECT_ID ?? "01a29f1e-0ce1-7e96-abc2-8eee7e3a50fa";
const OTHER_PROJECT_ID =
  process.env.LIVE_OTHER_PROJECT_ID ?? "01a2b90f-e192-77a8-8195-dc51d9fd6ddb";
const APPROVAL_TITLE = "مطلوب موافقة";
const BUDGET_TITLE = "تم اعتماد الموازنة";
const INFORMATIONAL_PREFIX = "تم تغيير صلاحية الوحدة";

test.skip(!LIVE, "Set LIVE_BACKEND=1 to run against the real backend");

interface LiveNotification {
  id: string;
  templateCode: string;
  title: string;
  link: string | null;
  entityType: string | null;
  entityId: string | null;
  projectId: string | null;
  isRead: boolean;
}

async function apiLogin(): Promise<string> {
  const res = await fetch(`${API_URL}/api/v1/platform/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({ email: EMAIL, password: PASSWORD }),
  });
  if (!res.ok) throw new Error(`Login failed: ${res.status}`);
  const data = (await res.json()) as { accessToken: string };
  return data.accessToken;
}

async function apiInbox(token: string): Promise<LiveNotification[]> {
  const res = await fetch(`${API_URL}/api/v1/platform/notifications/inbox?pageSize=50`, {
    headers: { Authorization: `Bearer ${token}`, Accept: "application/json" },
  });
  if (!res.ok) throw new Error(`Inbox failed: ${res.status}`);
  const data = (await res.json()) as { items: LiveNotification[] };
  return data.items;
}

async function signIn(page: Page, email: string, password: string) {
  await page.goto("/en/login");
  const emailInput = page.locator("#login-email");
  await emailInput.waitFor({ state: "visible" });
  const passwordInput = page.locator("#login-password");
  const submit = page.locator('button[type="submit"]');
  await expect(async () => {
    await emailInput.fill(email);
    await passwordInput.fill(password);
    await expect(submit).toBeEnabled({ timeout: 1_000 });
  }).toPass({ timeout: 15_000 });
  await submit.click();
  await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });
}

test("live notification click switches project, marks read, and opens the exact resource", async ({
  page,
}) => {
  test.setTimeout(180_000);

  // Creation + retrieval: the seeded backend already produced these rows through the worker.
  const token = await apiLogin();
  const inbox = await apiInbox(token);
  const approval = inbox.find(
    (item) =>
      item.templateCode === "approval.requested" &&
      item.entityType === "approval_instance" &&
      item.entityId,
  );
  expect(approval, "approval.requested notification must exist").toBeTruthy();
  const approvalInstanceId = approval!.entityId!;
  expect(approval!.link).toBe(`/system/approvals/instances/${approvalInstanceId}`);
  expect(approval!.projectId).toBe(TARGET_PROJECT_ID);

  const budget = inbox.find(
    (item) => item.templateCode === "cost.budget_approved" && item.entityType === "budget",
  );
  expect(budget, "cost.budget_approved notification must exist").toBeTruthy();
  expect(budget!.link).toBe(`/cost/budgets?budgetId=${budget!.entityId}`);
  expect(budget!.projectId).toBe(TARGET_PROJECT_ID);

  const informational = inbox.find(
    (item) => item.templateCode === "platform.entitlement_changed",
  );
  expect(informational, "platform.entitlement_changed notification must exist").toBeTruthy();

  // The recipient starts on a different project than the one named by the notification.
  await page.addInitScript((pid) => {
    localStorage.setItem("bonyan_active_project", pid);
  }, OTHER_PROJECT_ID);
  await signIn(page, EMAIL, PASSWORD);

  const projectSelect = page.getByLabel("Select project");
  await expect(projectSelect).toBeVisible({ timeout: 30_000 });
  await expect(projectSelect).toHaveValue(OTHER_PROJECT_ID);

  const permissionRequests: string[] = [];
  const readRequests: string[] = [];
  page.on("request", (request) => {
    const url = request.url();
    if (url.includes("/api/v1/platform/me/permissions")) {
      permissionRequests.push(url);
    }
    if (url.includes("/api/v1/platform/notifications/inbox/") && url.endsWith("/read")) {
      readRequests.push(url);
    }
  });

  // 1. Approval notification: switch project, refresh permissions, open the exact instance.
  await page.goto("/en/system/notifications");
  await expect(page.getByRole("heading", { name: "Notification Center" })).toBeVisible({
    timeout: 30_000,
  });
  await page
    .locator(`button[aria-label^="${APPROVAL_TITLE}"]`)
    .first()
    .click();

  await expect(page).toHaveURL(
    new RegExp(`/en/system/approvals/instances/${approvalInstanceId}$`),
    { timeout: 30_000 },
  );
  await expect(page.getByRole("heading", { name: "Approval Request" })).toBeVisible({
    timeout: 30_000,
  });
  await expect(page.getByText("Approved", { exact: true }).first()).toBeVisible();
  await expect(projectSelect).toHaveValue(TARGET_PROJECT_ID);
  expect(
    await page.evaluate(() => localStorage.getItem("bonyan_active_project")),
  ).toBe(TARGET_PROJECT_ID);
  await expect
    .poll(
      () => permissionRequests.some((url) => url.includes(`projectId=${TARGET_PROJECT_ID}`)),
      { timeout: 10_000 },
    )
    .toBe(true);
  await expect
    .poll(() => readRequests.some((url) => url.includes(`/inbox/${approval!.id}/read`)), {
      timeout: 10_000,
    })
    .toBe(true);
  await expect
    .poll(
      async () => {
        const items = await apiInbox(await apiLogin());
        return items.find((item) => item.id === approval!.id)?.isRead;
      },
      { timeout: 10_000 },
    )
    .toBe(true);

  // 2. Budget notification: switch project again and open the budget in the budgets screen.
  await page.goto("/en/system/notifications");
  await expect(projectSelect).toBeVisible({ timeout: 30_000 });
  await projectSelect.selectOption(OTHER_PROJECT_ID);
  await expect(projectSelect).toHaveValue(OTHER_PROJECT_ID);

  await page.locator(`button[aria-label^="${BUDGET_TITLE}"]`).first().click();
  await expect(page).toHaveURL(
    new RegExp(`/en/cost/budgets\\?budgetId=${budget!.entityId}$`),
    { timeout: 30_000 },
  );
  await expect(page.getByText("Budget detail").first()).toBeVisible({ timeout: 30_000 });
  await expect(projectSelect).toHaveValue(TARGET_PROJECT_ID);

  // 3. Informational notification: open the details drawer and stay on the same page.
  await page.goto("/en/system/notifications");
  await expect(page.getByRole("heading", { name: "Notification Center" })).toBeVisible({
    timeout: 30_000,
  });
  const notificationsUrl = page.url();
  await page
    .locator(`button[aria-label^="${INFORMATIONAL_PREFIX}"]`)
    .first()
    .click();
  const drawer = page.getByRole("dialog");
  await expect(drawer).toBeVisible();
  await expect(drawer.getByRole("heading", { name: INFORMATIONAL_PREFIX })).toBeVisible();
  await expect(drawer.getByText(informational!.body)).toBeVisible();
  await expect(drawer.getByText("This notification has no related page to open.")).toBeVisible();
  await expect(drawer.getByText("Read", { exact: true })).toBeVisible();
  expect(page.url()).toBe(notificationsUrl);
});
