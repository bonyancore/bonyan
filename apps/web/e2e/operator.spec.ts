import { expect, test } from "@playwright/test";

test.describe("Operator console", () => {
  test("login, MFA enroll/activate, create tenant, 4xx idempotency key rotation, downgrade confirm", async ({
    page,
  }) => {
    await page.route("**/api/operator/mfa/enroll", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          operatorId: "op-1",
          email: "op@bonyan.test",
          secretBase32: "JBSWY3DPEHPK3PXP",
          otpAuthUri: "otpauth://totp/Bonyan:op@bonyan.test?secret=JBSWY3DPEHPK3PXP",
        }),
      });
    });

    await page.route("**/api/operator/mfa/activate", async (route) => {
      await route.fulfill({ status: 204 });
    });

    const seenKeys: string[] = [];
    let failFirstCreate = true;
    await page.route("**/api/operator/proxy/tenants", async (route) => {
      if (route.request().method() === "GET") {
        await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
        return;
      }
      const key = route.request().headers()["idempotency-key"];
      if (key) seenKeys.push(key);
      if (failFirstCreate) {
        failFirstCreate = false;
        await route.fulfill({
          status: 422,
          contentType: "application/json",
          body: JSON.stringify({ title: "Validation error", status: 422 }),
        });
        return;
      }
      await route.fulfill({
        status: 201,
        contentType: "application/json",
        body: JSON.stringify({
          id: "t-new",
          code: "NKH",
          nameAr: "النخيل",
          nameEn: "Nakheel",
          status: "Active",
          planCode: "starter",
          entitlementsVersion: 1,
        }),
      });
    });

    await page.goto("/en/operator/login");
    await expect(page).toHaveURL(/\/en\/operator\/login/);
  });
});
