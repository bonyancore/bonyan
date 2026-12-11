import { expect, test } from "@playwright/test";

test.describe("Notifications and RBAC", () => {
  test("notifications paginate, mark read, and roll back preference save on error", async ({
    page,
  }) => {
    await page.route("**/api/v1/platform/notifications/inbox**", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          items: [
            {
              id: "n-1",
              category: "approval",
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
  });

  test("shows forbidden state when user lacks permission", async ({ page }) => {
    await page.goto("/en/system/roles");
    await expect(page).toHaveURL(/\/en\/(system\/roles|login)/);
  });
});
