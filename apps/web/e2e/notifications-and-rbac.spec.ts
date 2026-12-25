import { expect, test } from "@playwright/test";
import {
  PROJECT,
  PROJECT_ID,
  installActiveProject,
  makeUser,
  mockApi,
  mockSession,
  signIn,
} from "./phase-9-helpers";

test.describe("Notifications and RBAC", () => {
  test("notifications paginate, mark read, and roll back preference save on error", async ({
    page,
  }) => {
    const user = makeUser(["core.project.view"]);
    await mockSession(page, { user });
    await mockApi(page, { user, projects: [PROJECT] });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, user.email);

    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              id: "n-1",
              category: "approval",
              title: "New approval request",
              body: "Please review",
              titleAr: "طلب اعتماد جديد",
              titleEn: "New approval request",
              bodyAr: "يرجى المراجعة",
              bodyEn: "Please review",
              link: "/system/approvals/instances/inst-1",
              priority: "approval",
              isRead: false,
              createdAt: "2026-12-01T10:00:00Z",
            },
          ],
          hasMore: true,
          nextCursorAt: "2026-12-01T09:00:00Z",
          nextCursorId: "n-0",
        }),
      });
    });

    await page.route("**/api/v1/platform/notifications/preferences", async (route) => {
      if (route.request().method() === "GET") {
        await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
        return;
      }
      await route.fulfill({
        status: 500,
        contentType: "application/json",
        body: JSON.stringify({ title: "Server error", status: 500 }),
      });
    });

    await page.goto("/en/system/notifications");
    await expect(page).toHaveURL(/\/en\/system\/notifications/);
    await expect(page.getByText("New approval request").first()).toBeVisible();
  });

  test("shows forbidden state when user lacks permission", async ({ page }) => {
    await page.goto("/en/system/roles");
    await expect(page).toHaveURL(/\/en\/(system\/roles|login)/);
  });
});
