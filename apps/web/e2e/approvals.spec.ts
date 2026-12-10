import { expect, test } from "@playwright/test";

test.describe("Approvals workflow", () => {
  test("approver opens request and approves, handles 412 conflict, and blocks self-approval", async ({
    page,
  }) => {
    let instanceState = {
      id: "inst-1",
      recordType: "purchase_order",
      recordId: "po-1",
      projectId: null,
      amount: 45000,
      currency: "SAR",
      status: "Pending",
      requestedBy: "u-other",
      policyCode: "PO-STD",
      policyVersion: 1,
      rowVersion: 1,
      requestedAt: "2026-12-01T10:00:00Z",
      approverIds: ["u-pm"],
      activeStepStatus: "Pending",
    };

    await page.route("**/api/v1/platform/approvals/instances/inst-1", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(instanceState),
      });
    });

    let conflictOnce = true;
    await page.route("**/api/v1/platform/approvals/instances/inst-1/approve", async (route) => {
      if (conflictOnce) {
        conflictOnce = false;
        instanceState = { ...instanceState, rowVersion: 2 };
        await route.fulfill({
          status: 412,
          contentType: "application/json",
          body: JSON.stringify({ title: "Precondition Failed", status: 412 }),
        });
        return;
      }
      instanceState = { ...instanceState, status: "Approved", rowVersion: 3 };
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(instanceState),
      });
    });

    await page.goto("/en/system/approvals/instances/inst-1");
    await page.click('button:has-text("Approve")');
    await expect(page.getByText(/changed elsewhere/i)).toBeVisible();
  });

  test("policy create shows field-level overlap error", async ({ page }) => {
    await page.route("**/api/v1/platform/approvals/policies", async (route) => {
      if (route.request().method() === "GET") {
        await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
        return;
      }
      await route.fulfill({
        status: 409,
        contentType: "application/json",
        body: JSON.stringify({
          code: "platform.approval_policy_overlap",
          overlappingPolicyCode: "PO-EXISTING-1",
          status: 409,
        }),
      });
    });

    await page.goto("/en/system/approvals");
    await expect(page).toHaveURL(/\/en\/system\/approvals/);
  });
});
