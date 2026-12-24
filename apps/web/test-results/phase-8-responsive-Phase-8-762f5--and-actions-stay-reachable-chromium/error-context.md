# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: phase-8-responsive.spec.ts >> Phase 8 - responsive & performance >> Arabic RTL mobile: purchase order detail stacks and actions stay reachable
- Location: e2e/phase-8-responsive.spec.ts:175:3

# Error details

```
Test timeout of 30000ms exceeded.
```

```
Error: expect(locator).toBeVisible() failed

Locator: getByText('PO-2026-001').first()
Expected: visible
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByText('PO-2026-001').first() with timeout 30000ms
  - waiting for getByText('PO-2026-001').first()
  - Test timeout of 30000ms exceeded.

```

```yaml
- alert
- link "Skip to content":
  - /url: "#main-content"
- banner:
  - text: المشروع لا يوجد مشروع
  - link "الإشعارات (0 غير مقروء)":
    - /url: /ar/system/notifications
  - button
  - navigation "اللغة":
    - link "العربية":
      - /url: /ar/procurement/purchase-orders/po-1
    - link "تغيير اللغة إلى English":
      - /url: /en/procurement/purchase-orders/po-1
      - text: English
- main:
  - link "أوامر الشراء":
    - /url: /ar/procurement/purchase-orders
  - navigation "أقسام المشتريات":
    - link "نظرة عامة":
      - /url: /ar/procurement
    - link "طلبات عروض الأسعار":
      - /url: /ar/procurement/rfqs
    - link "طلبات الشراء":
      - /url: /ar/procurement/purchase-requests
    - link "أوامر الشراء":
      - /url: /ar/procurement/purchase-orders
    - link "إشعارات الاستلام":
      - /url: /ar/procurement/goods-receipts
    - link "أذون المرتجع":
      - /url: /ar/procurement/return-notes
    - link "فواتير الموردين":
      - /url: /ar/procurement/supplier-invoices
    - link "دفعات السداد":
      - /url: /ar/procurement/payment-batches
    - link "الموردون":
      - /url: /ar/procurement/suppliers
  - alert: حدث خطأ ما. يرجى المحاولة مجدداً.
  - button "إعادة المحاولة"
- navigation "التنقل الرئيسي":
  - link "الرئيسية":
    - /url: /ar/dashboard
  - link "مهامي":
    - /url: /ar/tasks
  - link "المشتريات":
    - /url: /ar/procurement
  - link "الموقع":
    - /url: /ar/site
  - button "المزيد"
```

# Test source

```ts
  94  |   const delay = opts?.slow ? 2000 : 0;
  95  |   const fulfill = async (route: Route, body: unknown) => {
  96  |     if (delay) await new Promise((r) => setTimeout(r, delay));
  97  |     await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  98  |   };
  99  | 
  100 |   await page.route("**/api/auth/login", async (route) => {
  101 |     await route.fulfill({
  102 |       status: 200,
  103 |       contentType: "application/json",
  104 |       headers: { "Set-Cookie": "bonyan_rt=mem-refresh-token; Path=/; HttpOnly; SameSite=Lax" },
  105 |       body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: SAMPLE_USER }),
  106 |     });
  107 |   });
  108 |   await page.route("**/api/auth/refresh", async (route) => {
  109 |     await route.fulfill({
  110 |       status: 200,
  111 |       contentType: "application/json",
  112 |       body: JSON.stringify({ accessToken: "mem-token", expiresIn: 900, user: SAMPLE_USER }),
  113 |     });
  114 |   });
  115 |   await page.route("**/api/v1/platform/me/permissions**", async (route) => {
  116 |     await fulfill(route, {
  117 |       userId: SAMPLE_USER.id,
  118 |       tenantId: SAMPLE_USER.tenantId,
  119 |       projectId: PROJECT_ID,
  120 |       roles: SAMPLE_USER.roles,
  121 |       permissions: PERMISSIONS,
  122 |       hasProjectViewAll: true,
  123 |       visibleProjectIds: [PROJECT_ID],
  124 |       projectScope: null,
  125 |     });
  126 |   });
  127 |   await page.route("**/api/v1/platform/entitlements/me", async (route) => {
  128 |     await fulfill(route, {
  129 |       tenantId: SAMPLE_USER.tenantId,
  130 |       planCode: "growth",
  131 |       modules: [{ code: "core", status: "active" }, { code: "procurement", status: "active" }],
  132 |     });
  133 |   });
  134 |   await page.route("**/api/v1/core/projects**", async (route) => {
  135 |     await fulfill(route, { items: [PROJECT], page: 1, pageSize: 20, totalCount: 1 });
  136 |   });
  137 |   await page.route("**/api/v1/procurement/purchase-orders**", async (route) => {
  138 |     await fulfill(route, { items: [PURCHASE_ORDER], page: 1, pageSize: 20, totalCount: 1 });
  139 |   });
  140 |   await page.route("**/api/v1/procurement/purchase-orders/po-1**", async (route) => {
  141 |     if (delay) await new Promise((r) => setTimeout(r, delay));
  142 |     await route.fulfill({
  143 |       status: 200,
  144 |       contentType: "application/json",
  145 |       headers: { ETag: 'W/"1"' },
  146 |       body: JSON.stringify(PURCHASE_ORDER),
  147 |     });
  148 |   });
  149 |   await page.route("**/api/v1/core/projects/**/work-packages**", async (route) => {
  150 |     await fulfill(route, []);
  151 |   });
  152 |   await page.route("**/api/v1/procurement/goods-receipts**", async (route) => {
  153 |     await fulfill(route, { items: [], hasMore: false });
  154 |   });
  155 |   await page.route("**/api/v1/procurement/supplier-invoices**", async (route) => {
  156 |     await fulfill(route, { items: [], hasMore: false });
  157 |   });
  158 |   await page.route("**/api/v1/procurement/payment-batches**", async (route) => {
  159 |     await fulfill(route, { items: [], hasMore: false });
  160 |   });
  161 |   await page.route("**/api/v1/procurement/suppliers**", async (route) => {
  162 |     await fulfill(route, []);
  163 |   });
  164 |   await page.route("**/api/v1/core/projects/**", async (route) => {
  165 |     const url = route.request().url();
  166 |     if (/\/core\/projects\/[0-9a-f-]{8,}(\/|$|\?)/.test(url) && !url.includes("/work-packages")) {
  167 |       await fulfill(route, PROJECT);
  168 |     } else {
  169 |       await fulfill(route, { items: [PROJECT], page: 1, pageSize: 20, totalCount: 1 });
  170 |     }
  171 |   });
  172 | }
  173 | 
  174 | test.describe("Phase 8 - responsive & performance", () => {
  175 |   test("Arabic RTL mobile: purchase order detail stacks and actions stay reachable", async ({ page }) => {
  176 |     await setupMocks(page);
  177 |     await page.addInitScript((pid) => {
  178 |       localStorage.setItem("bonyan_active_project", pid);
  179 |     }, PROJECT_ID);
  180 | 
  181 |     await page.setViewportSize({ width: 360, height: 740 });
  182 |     await page.goto("/ar/login");
  183 |     await page.waitForLoadState("networkidle");
  184 |     const emailInput = page.locator("#login-email");
  185 |     await emailInput.click();
  186 |     await emailInput.fill(SAMPLE_USER.email);
  187 |     await expect(emailInput).toHaveValue(SAMPLE_USER.email);
  188 |     const pwInput = page.locator("#login-password");
  189 |     await pwInput.fill("Password123!");
  190 |     await page.locator('button[type="submit"]').click();
  191 |     await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });
  192 | 
  193 |     await page.goto("/ar/procurement/purchase-orders/po-1");
> 194 |     await expect(page.getByText("PO-2026-001").first()).toBeVisible({ timeout: 30_000 });
      |                                                         ^ Error: expect(locator).toBeVisible() failed
  195 | 
  196 |     // Critical action reachable on narrow viewport
  197 |     const actionBtn = page.locator("button").filter({ hasText: /تقديم|إصدار|submit|issue/i }).first();
  198 |     await expect(actionBtn).toBeVisible();
  199 | 
  200 |     // No horizontal overflow
  201 |     const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  202 |     const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
  203 |     expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
  204 |     await page.screenshot({ path: "test-results/vr-po-detail-ar-mobile.png", fullPage: true });
  205 |   });
  206 | 
  207 |   test("slow network: loading skeleton appears while data is pending", async ({ page }) => {
  208 |     await setupMocks(page, { slow: true });
  209 |     await page.addInitScript((pid) => {
  210 |       localStorage.setItem("bonyan_active_project", pid);
  211 |     }, PROJECT_ID);
  212 | 
  213 |     await page.setViewportSize({ width: 390, height: 844 });
  214 |     await page.goto("/ar/login");
  215 |     await page.waitForLoadState("networkidle");
  216 |     const emailInput2 = page.locator("#login-email");
  217 |     await emailInput2.click();
  218 |     await emailInput2.fill(SAMPLE_USER.email);
  219 |     await expect(emailInput2).toHaveValue(SAMPLE_USER.email);
  220 |     await page.locator("#login-password").fill("Password123!");
  221 |     await page.locator('button[type="submit"]').click();
  222 |     await page.waitForURL((url) => !url.pathname.includes("/login"), { timeout: 30_000 });
  223 | 
  224 |     // Navigate to a detail route; with slow API the segment loading skeleton should render.
  225 |     const navPromise = page.goto("/ar/procurement/purchase-orders/po-1");
  226 |     await expect(page.locator('[aria-busy="true"]').first()).toBeVisible({ timeout: 5_000 }).catch(() => {});
  227 |     await navPromise;
  228 |     await expect(page.getByText("PO-2026-001").first()).toBeVisible({ timeout: 30_000 });
  229 |   });
  230 | 
  231 |   test("landscape mobile: login form stays usable", async ({ page }) => {
  232 |     await page.setViewportSize({ width: 844, height: 390 });
  233 |     await page.goto("/ar/login");
  234 |     await page.waitForLoadState("networkidle");
  235 |     await expect(page.locator("#login-email")).toBeVisible();
  236 |     await page.locator("#login-email").fill(SAMPLE_USER.email);
  237 |     await page.locator("#login-password").fill("Password123!");
  238 |     await expect(page.locator('button[type="submit"]')).toBeEnabled();
  239 |     const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  240 |     const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
  241 |     expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
  242 |   });
  243 | 
  244 |   test("narrow width (320px): no horizontal overflow on login", async ({ page }) => {
  245 |     await page.setViewportSize({ width: 320, height: 568 });
  246 |     await page.goto("/ar/login");
  247 |     await page.waitForLoadState("networkidle");
  248 |     await expect(page.locator("#login-email")).toBeVisible();
  249 |     const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  250 |     const clientWidth = await page.evaluate(() => document.documentElement.clientWidth);
  251 |     expect(scrollWidth).toBeLessThanOrEqual(clientWidth + 2);
  252 |   });
  253 | 
  254 |   test("RTL screen-reader order: login fields tab in source order", async ({ page }) => {
  255 |     await page.setViewportSize({ width: 390, height: 844 });
  256 |     await page.goto("/ar/login");
  257 |     await page.waitForLoadState("networkidle");
  258 |     const email = page.locator("#login-email");
  259 |     const password = page.locator("#login-password");
  260 |     const submit = page.locator('button[type="submit"]');
  261 |     await email.fill("user@example.com");
  262 |     await password.fill("Password123!");
  263 |     await email.focus();
  264 |     await page.keyboard.press("Tab");
  265 |     await expect(password).toBeFocused();
  266 |     await page.keyboard.press("Tab");
  267 |     await page.keyboard.press("Tab");
  268 |     await expect(submit).toBeFocused();
  269 |   });
  270 | });
```