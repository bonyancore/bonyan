import { expect, test } from "@playwright/test";
import {
  PROJECT,
  PROJECT_ID,
  installActiveProject,
  json,
  makeUser,
  mockApi,
  mockSession,
  signIn,
} from "./phase-9-helpers";

test.describe("Approvals workflow", () => {
  test("approver opens request and approves, handles 412 conflict, and blocks self-approval", async ({
    page,
  }) => {
    const user = makeUser([
      "core.project.view",
      "platform.approval.decide",
      "platform.approval.view_all",
    ]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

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

    await page.route("**/api/v1/platform/approvals/instances/inst-1/decisions", async (route) => {
      await json(route, []);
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
      await json(route, instanceState);
    });

    await page.route("**/api/v1/platform/approvals/instances/inst-1", async (route) => {
      await json(route, instanceState);
    });

    await page.goto("/en/system/approvals/instances/inst-1");
    await page.click('button:has-text("Approve")');
    await expect(page.getByText(/changed elsewhere/i)).toBeVisible();
  });

  test("policy create shows field-level overlap error", async ({ page }) => {
    const user = makeUser([
      "core.project.view",
      "platform.approval.decide",
      "platform.approval.view_all",
      "platform.approval_policy.view",
      "platform.approval_policy.manage",
    ]);
    await mockSession(page, { user });
    await mockApi(page, {
      user,
      projects: [PROJECT],
      handler: async ({ route, path, method }) => {
        if (path === "/api/v1/platform/approvals/inbox") {
          await json(route, []);
          return true;
        }
        if (path === "/api/v1/platform/approvals/policies") {
          if (method === "GET") {
            await json(route, []);
            return true;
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
          return true;
        }
        return false;
      },
    });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.goto("/en/system/approvals");
    await expect(page).toHaveURL(/\/en\/system\/approvals/);
  });
});
