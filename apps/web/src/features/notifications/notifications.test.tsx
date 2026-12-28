// @vitest-environment happy-dom
import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { fetchNotificationInbox, type NotificationDto } from "./api";
import { getSafeNotificationLink } from "./notification-link";
import {
  resolveNotificationAction,
  type NotificationActionSource,
} from "./notification-action-resolver";
import { NotificationDetailContent } from "./notification-detail-drawer";

const h = vi.hoisted(() => ({
  push: vi.fn(),
  replace: vi.fn(),
  markRead: vi.fn(),
  archive: vi.fn(),
  markAllRead: vi.fn(),
  activateProject: vi.fn<(id: string) => Promise<boolean>>(),
  inboxItems: [] as Array<Record<string, unknown>>,
  unreadCount: 2,
  activeProjectId: "proj-active",
  projects: [{ id: "proj-active", code: "P-1", nameAr: "مشروع", nameEn: "Project" }],
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: h.push, replace: h.replace }),
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    projects: h.projects,
    activeProject: h.projects[0] ?? null,
    activeProjectId: h.activeProjectId,
    setActiveProjectId: vi.fn(),
    activateProject: h.activateProject,
    isLoading: false,
    isSwitching: false,
  }),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({ user: { numerals: "western" } }),
}));

vi.mock("@/features/authorization", () => ({
  PERMISSIONS: { NOTIFICATION_MANAGE_TEMPLATES: "platform.notification.templates.manage" },
  useCan: () => false,
}));

vi.mock("./queries", () => ({
  useUnreadNotificationCount: () => ({ data: h.unreadCount }),
  useNotificationInbox: () => ({
    data: {
      pages: [
        {
          items: h.inboxItems,
          hasMore: false,
          nextCursorCreatedAt: null,
          nextCursorId: null,
        },
      ],
    },
    isLoading: false,
    isError: false,
    error: null,
    hasNextPage: false,
    isFetchingNextPage: false,
    fetchNextPage: vi.fn(),
    refetch: vi.fn(),
  }),
  useMarkNotificationRead: () => ({
    mutate: h.markRead,
    mutateAsync: vi.fn(),
    isPending: false,
  }),
  useArchiveNotification: () => ({ mutate: h.archive, isPending: false }),
  useMarkAllNotificationsRead: () => ({ mutate: h.markAllRead, isPending: false }),
  useNotificationPreferences: () => ({ data: [] }),
  useUpdateNotificationPreference: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useUpdateQuietHours: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useNotificationTemplates: () => ({ data: [] }),
  useUpdateNotificationTemplate: () => ({ mutateAsync: vi.fn(), isPending: false }),
}));

import { NotificationsInbox } from "./notifications-inbox";

const inboxItem: NotificationDto = {
  id: "n1",
  templateCode: "approval.requested",
  category: "approval",
  title: "طلب اعتماد أمر شراء",
  body: "PO-1068 بانتظار قرارك",
  link: "/system/approvals/instances/inst-1",
  entityType: "approval_instance",
  entityId: "inst-1",
  priority: "normal",
  isRead: false,
  isArchived: false,
  createdAt: new Date().toISOString(),
};

const informationalItem: NotificationDto = {
  id: "n2",
  templateCode: "platform.tenant_plan_changed",
  category: "account",
  title: "تم تغيير خطة الاشتراك",
  body: "تغيرت الخطة من starter إلى growth.",
  link: "/settings/subscription",
  entityType: "tenant_plan",
  entityId: null,
  priority: "high",
  isRead: false,
  isArchived: false,
  createdAt: new Date().toISOString(),
};

const englishApproval: NotificationDto = {
  id: "n-1",
  templateCode: "approval.requested",
  category: "approval",
  title: "New approval request",
  body: "Review the purchase order",
  link: "/system/approvals/instances/inst-1",
  entityType: "approval_instance",
  entityId: "inst-1",
  priority: "normal",
  isRead: false,
  isArchived: false,
  createdAt: new Date().toISOString(),
};

const englishInformational: NotificationDto = {
  id: "n-2",
  templateCode: "platform.tenant_plan_changed",
  category: "account",
  title: "Subscription plan changed",
  body: "Your plan changed from starter to growth.",
  link: "/settings/subscription",
  entityType: "tenant_plan",
  entityId: null,
  priority: "high",
  isRead: false,
  isArchived: false,
  createdAt: new Date().toISOString(),
};

const englishParty: NotificationDto = {
  id: "n-3",
  templateCode: "core.party_duplicate",
  category: "core",
  title: "Possible duplicate party",
  body: "Two party records look similar.",
  link: null,
  entityType: "party",
  entityId: "party-1",
  priority: "normal",
  isRead: false,
  isArchived: false,
  createdAt: new Date().toISOString(),
};

const baseSource: NotificationActionSource = {
  templateCode: "approval.requested",
  category: "approval",
  entityType: "approval_instance",
  entityId: "inst-1",
  projectId: null,
  moduleCode: "platform",
  link: "/system/approvals/instances/inst-1",
};

function setItems(items: NotificationDto[]) {
  h.inboxItems = items as unknown as Array<Record<string, unknown>>;
}

function renderInbox(locale: "ar" | "en" = "en") {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider
        locale={locale}
        messages={locale === "ar" ? arMessages : enMessages}
      >
        <ToastProvider>
          <NotificationsInbox />
        </ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  h.unreadCount = 2;
  h.activeProjectId = "proj-active";
  h.projects = [{ id: "proj-active", code: "P-1", nameAr: "مشروع", nameEn: "Project" }];
  h.activateProject.mockResolvedValue(true);
  setItems([inboxItem, informationalItem]);
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

describe("notification action resolver", () => {
  it("resolves approval requested to the exact instance with the review label", () => {
    const result = resolveNotificationAction(baseSource);
    expect(result).toEqual({
      type: "navigate",
      href: "/system/approvals/instances/inst-1",
      actionLabelKey: "reviewApproval",
      destination: "approval_instance",
    });
  });

  it("resolves approval approved and rejected to the instance with the view label", () => {
    for (const templateCode of ["approval.approved", "approval.rejected"]) {
      const result = resolveNotificationAction({ ...baseSource, templateCode });
      expect(result).toMatchObject({
        type: "navigate",
        href: "/system/approvals/instances/inst-1",
        actionLabelKey: "viewApproval",
        destination: "approval_instance",
      });
    }
  });

  it("resolves procurement entity types to their exact detail pages", () => {
    const cases: Array<[string, string, string]> = [
      ["purchase_order", "/procurement/purchase-orders/po-1", "viewPurchaseOrder"],
      ["purchase_request", "/procurement/purchase-requests/pr-1", "viewPurchaseRequest"],
      ["supplier_invoice", "/procurement/supplier-invoices/inv-1", "viewSupplierInvoice"],
      ["payment_batch", "/procurement/payment-batches/pb-1", "viewPaymentBatch"],
      ["goods_receipt", "/procurement/goods-receipts/gr-1", "viewGoodsReceipt"],
      ["site_request", "/site/requests/sr-1", "viewSiteRequest"],
    ];
    for (const [entityType, href, actionLabelKey] of cases) {
      const result = resolveNotificationAction({
        templateCode: "generic.event",
        category: "procurement",
        entityType,
        entityId: href.split("/").pop() ?? null,
        link: "/some/generic/module",
      });
      expect(result).toMatchObject({ type: "navigate", href, actionLabelKey });
    }
  });

  it("resolves budget notifications to the budget query parameter, taking precedence over the generic link", () => {
    const result = resolveNotificationAction({
      templateCode: "cost.budget_approved",
      category: "budget",
      entityType: "budget",
      entityId: "bud-9",
      link: "/cost/budgets",
    });
    expect(result).toEqual({
      type: "navigate",
      href: "/cost/budgets?budgetId=bud-9",
      actionLabelKey: "viewBudget",
      destination: "budget",
    });
  });

  it("resolves cash forecast notifications to the cash forecast route", () => {
    const shortfall = resolveNotificationAction({
      templateCode: "cash.shortfall_detected",
      category: "cashflow",
      entityType: "cash_forecast",
      entityId: null,
      projectId: "proj-1",
      link: "/cash/forecast",
    });
    expect(shortfall).toEqual({
      type: "navigate",
      href: "/cash/forecast",
      actionLabelKey: "reviewCashForecast",
      destination: "cash_forecast",
    });

    const refreshed = resolveNotificationAction({
      templateCode: "cash.forecast_refreshed",
      category: "cashflow",
      entityType: "cash_forecast",
      entityId: null,
      projectId: "proj-1",
      link: "/cash/forecast",
    });
    expect(refreshed).toMatchObject({
      type: "navigate",
      href: "/cash/forecast",
      actionLabelKey: "viewCashForecast",
    });
  });

  it("resolves sensitive permission grants to the exact role query parameter", () => {
    const result = resolveNotificationAction({
      templateCode: "PLT.SECURITY.SENSITIVE_GRANT",
      category: "security",
      entityType: "role",
      entityId: "role-7",
      link: null,
    });
    expect(result).toEqual({
      type: "navigate",
      href: "/system/roles?roleId=role-7",
      actionLabelKey: "viewRole",
      destination: "role",
    });

    expect(
      resolveNotificationAction({
        templateCode: "PLT.SECURITY.SENSITIVE_GRANT",
        category: "security",
        entityType: "role",
        entityId: null,
        link: null,
      }),
    ).toEqual({
      type: "details",
      relatedHref: "/system/roles",
      relatedActionLabelKey: "viewRoles",
    });
  });

  it("resolves invitation notifications to details with a safe users screen CTA", () => {
    expect(
      resolveNotificationAction({
        templateCode: "platform.user_invited",
        category: "account",
        entityType: "user_invitation",
        entityId: "inv-1",
        link: "/welcome",
      }),
    ).toMatchObject({
      type: "details",
      relatedHref: "/system/users",
      relatedActionLabelKey: "openInvitation",
    });
  });

  it("keeps plan and entitlement notifications informational", () => {
    expect(
      resolveNotificationAction({
        templateCode: "platform.tenant_plan_changed",
        category: "account",
        entityType: "tenant_plan",
        link: "/settings/subscription",
      }),
    ).toEqual({ type: "details" });
    expect(
      resolveNotificationAction({
        templateCode: "platform.entitlement_changed",
        category: "account",
        entityType: "tenant_entitlement",
        link: null,
      }),
    ).toEqual({ type: "details" });
  });

  it("falls back to details for unsupported entity types", () => {
    expect(
      resolveNotificationAction({
        templateCode: "unknown.template",
        category: "system",
        entityType: "some_future_entity",
        entityId: "e-1",
        link: null,
      }),
    ).toEqual({ type: "details" });
  });

  it("never builds an invalid URL when the entity ID is missing", () => {
    const result = resolveNotificationAction({
      templateCode: "procurement.po_updated",
      category: "procurement",
      entityType: "purchase_order",
      entityId: null,
      link: null,
    });
    expect(result).toEqual({ type: "details" });
  });

  it("resolves guarantees to the exact guarantee detail page even if the stored link is stale", () => {
    expect(
      resolveNotificationAction({
        templateCode: "con.guarantee.expiring",
        category: "contracts",
        entityType: "guarantee",
        entityId: "g-1",
        link: "/contracts/c-1/guarantees/g-1",
      }),
    ).toEqual({
      type: "navigate",
      href: "/contracts/guarantees/g-1",
      actionLabelKey: "viewGuarantee",
      destination: "guarantee",
    });
  });

  it("keeps safe relative links as the third-tier fallback", () => {
    expect(
      resolveNotificationAction({
        templateCode: "contracts.payment_application_updated",
        category: "contracts",
        entityType: "payment_application",
        entityId: "pa-1",
        link: "/ar/contracts/payment-applications/pa-1",
      }),
    ).toEqual({
      type: "navigate",
      href: "/contracts/payment-applications/pa-1",
      actionLabelKey: "viewRelatedAction",
      destination: "link",
    });
  });

  it("rejects external, protocol-relative, and script URLs", () => {
    for (const link of [
      "https://evil.example/phish",
      "//evil.example/phish",
      "javascript:alert(1)",
      "data:text/html,<script>alert(1)</script>",
      "/\\evil.example",
    ]) {
      expect(
        resolveNotificationAction({
          templateCode: "generic.event",
          category: "system",
          link,
        }),
      ).toEqual({ type: "details" });
    }
  });

  it("safely encodes dynamic entity identifiers", () => {
    const result = resolveNotificationAction({
      templateCode: "procurement.pr_updated",
      category: "procurement",
      entityType: "purchase_request",
      entityId: "pr7/../../admin",
      link: null,
    });
    expect(result).toMatchObject({
      type: "navigate",
      href: `/procurement/purchase-requests/${encodeURIComponent("pr7/../../admin")}`,
    });
  });
});

describe("notifications", () => {
  it("validates notification links safely", () => {
    expect(getSafeNotificationLink("/system/approvals/instances/1")).toBe(
      "/system/approvals/instances/1",
    );
    expect(getSafeNotificationLink("/ar/system/approvals/instances/1")).toBe(
      "/system/approvals/instances/1",
    );
    expect(getSafeNotificationLink("https://evil.example/phish")).toBeNull();
    expect(getSafeNotificationLink("//evil.example/phish")).toBeNull();
    expect(getSafeNotificationLink("javascript:alert(1)")).toBeNull();
    expect(getSafeNotificationLink("data:text/html,hi")).toBeNull();
    expect(getSafeNotificationLink("/\\evil.example")).toBeNull();
    expect(getSafeNotificationLink("/ar//evil.example")).toBeNull();
    expect(getSafeNotificationLink("/path\nwith-newline")).toBeNull();
    expect(getSafeNotificationLink(null)).toBeNull();
  });

  it("sends both cursorCreatedAt and cursorId together when paginating", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          items: [],
          hasMore: false,
          nextCursorCreatedAt: null,
          nextCursorId: null,
        }),
        { status: 200, headers: { "content-type": "application/json" } },
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await fetchNotificationInbox({
      cursor: { cursorCreatedAt: "2026-12-10T01:00:00Z", cursorId: "n-10" },
      pageSize: 25,
      unreadOnly: true,
      includeArchived: false,
    });

    const [url] = fetchMock.mock.calls[0];
    expect(String(url)).toContain("cursorCreatedAt=2026-12-10T01%3A00%3A00Z");
    expect(String(url)).toContain("cursorId=n-10");
  });

  it("renders Notification Center, clickable inbox items, and preferences matrix in Arabic", () => {
    const qc = new QueryClient();
    const html = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="ar" messages={arMessages}>
          <ToastProvider>
            <NotificationsInbox />
          </ToastProvider>
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );

    expect(html).toContain("مركز الإشعارات");
    expect(html).toContain("يحتاج قراراً");
    expect(html).toContain("طلب اعتماد أمر شراء");
    expect(html).toContain("كيف تُنبَّه");
    expect(html).toContain("قريباً");
    expect(html).toContain("الإشعارات الأمنية وطلبات الاعتماد لا يمكن إيقافها");
    // Every notification, navigable or informational, is a single clickable button surface.
    expect(html).toContain("طلب اعتماد أمر شراء — فتح الصفحة المرتبطة");
    expect(html).toContain("تم تغيير خطة الاشتراك — عرض التفاصيل");
    // Mark-read and archive stay separate sibling buttons.
    expect(html).toContain('title="تحديد كمقروء"');
    expect(html).toContain('title="أرشفة"');

    const enHtml = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="en" messages={enMessages}>
          <ToastProvider>
            <NotificationsInbox />
          </ToastProvider>
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );
    expect(enHtml).toContain("Notification Center");
    expect(enHtml).toContain("Needs decision");
    expect(enHtml).toContain("Open related page");
    expect(enHtml).toContain("Show details");
  });

  it("renders notification details in Arabic and English without exposing raw HTML", () => {
    const notification: NotificationDto = {
      ...informationalItem,
      body: "التوقع يظهر 3 أسابيع تحت الحد <script>alert(1)</script>",
    };
    const action = {
      type: "details" as const,
      relatedHref: "/cash/forecast",
      relatedActionLabelKey: "reviewCashForecast",
    };

    const renderMarkup = (
      locale: "ar" | "en",
      messages: typeof arMessages | typeof enMessages,
    ) =>
      renderToStaticMarkup(
        <QueryClientProvider client={new QueryClient()}>
          <NextIntlClientProvider locale={locale} messages={messages}>
            <NotificationDetailContent notification={notification} action={action} />
          </NextIntlClientProvider>
        </QueryClientProvider>,
      );

    const arHtml = renderMarkup("ar", arMessages);
    expect(arHtml).toContain("التوقع يظهر 3 أسابيع تحت الحد");
    expect(arHtml).toContain("&lt;script&gt;alert(1)&lt;/script&gt;");
    expect(arHtml).not.toContain("<script>alert(1)</script>");
    expect(arHtml).toContain("الفئة");
    expect(arHtml).toContain("الأولوية");
    expect(arHtml).toContain("المصدر");

    const enHtml = renderMarkup("en", enMessages);
    expect(enHtml).toContain("Category");
    expect(enHtml).toContain("Priority");
    expect(enHtml).toContain("Received");
    expect(enHtml).toContain("Unread");
    expect(enHtml).not.toContain("n2");
  });
});

describe("notifications inbox interactions", () => {
  it("navigates directly on click and marks an unread notification read", async () => {
    setItems([englishApproval]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /New approval request/ }));

    await waitFor(() =>
      expect(h.push).toHaveBeenCalledWith("/system/approvals/instances/inst-1"),
    );
    expect(h.markRead).toHaveBeenCalledWith("n-1");
  });

  it("opens the details drawer for an informational notification and closes it", async () => {
    setItems([englishInformational]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /Subscription plan changed/ }));
    const drawer = await screen.findByRole("dialog");
    expect(within(drawer).getByText("Your plan changed from starter to growth.")).toBeTruthy();
    expect(h.push).not.toHaveBeenCalled();
    expect(h.markRead).toHaveBeenCalledWith("n-2");

    const closeButtons = within(drawer).getAllByRole("button", { name: "Close" });
    fireEvent.click(closeButtons[0]);
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("navigates from the drawer CTA to the related resource and closes the drawer", async () => {
    setItems([englishParty]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /Possible duplicate party/ }));
    const drawer = await screen.findByRole("dialog");
    await userEvent.click(within(drawer).getByRole("button", { name: "Open parties" }));

    await waitFor(() => expect(h.push).toHaveBeenCalledWith("/master-data/parties"));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("does not send a read request for an already read notification", async () => {
    setItems([{ ...englishApproval, isRead: true }]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /New approval request/ }));

    await waitFor(() =>
      expect(h.push).toHaveBeenCalledWith("/system/approvals/instances/inst-1"),
    );
    expect(h.markRead).not.toHaveBeenCalled();
  });

  it("does not block navigation when the mark-read request is slow", async () => {
    h.markRead.mockImplementation(() => new Promise(() => undefined));
    setItems([englishApproval]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /New approval request/ }));

    await waitFor(() =>
      expect(h.push).toHaveBeenCalledWith("/system/approvals/instances/inst-1"),
    );
    expect(h.markRead).toHaveBeenCalledWith("n-1");
  });

  it("keeps archive and mark-read controls independent from row navigation", async () => {
    setItems([englishApproval]);
    renderInbox("en");

    fireEvent.click(screen.getByTitle("Mark as read"));
    expect(h.markRead).toHaveBeenCalledWith("n-1");
    expect(h.push).not.toHaveBeenCalled();

    fireEvent.click(screen.getByTitle("Archive"));
    expect(h.archive).toHaveBeenCalledWith("n-1");
    expect(h.push).not.toHaveBeenCalled();
  });

  it("switches to the notification project before navigating", async () => {
    h.activeProjectId = "proj-active";
    h.projects = [
      { id: "proj-active", code: "P-1", nameAr: "مشروع", nameEn: "Project" },
      { id: "proj-other", code: "P-2", nameAr: "آخر", nameEn: "Other" },
    ];
    h.activateProject.mockResolvedValue(true);
    setItems([{ ...englishApproval, id: "n-proj", projectId: "proj-other" }]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /New approval request/ }));

    await waitFor(() =>
      expect(h.push).toHaveBeenCalledWith("/system/approvals/instances/inst-1"),
    );
    expect(h.activateProject).toHaveBeenCalledWith("proj-other");
  });

  it("keeps the details drawer open and shows an error when the project switch fails", async () => {
    h.activeProjectId = "proj-active";
    h.projects = [
      { id: "proj-active", code: "P-1", nameAr: "مشروع", nameEn: "Project" },
      { id: "proj-other", code: "P-2", nameAr: "آخر", nameEn: "Other" },
    ];
    h.activateProject.mockResolvedValue(false);
    setItems([{ ...englishApproval, id: "n-fail", projectId: "proj-other" }]);
    renderInbox("en");

    await userEvent.click(screen.getByRole("button", { name: /New approval request/ }));

    const drawer = await screen.findByRole("dialog");
    expect(within(drawer).getByText("Review the purchase order")).toBeTruthy();
    expect(h.push).not.toHaveBeenCalled();
    expect(within(drawer).getByRole("alert").textContent).toMatch(/Could not switch to the project/);
    expect(within(drawer).getByRole("button", { name: /Review approval/i })).toBeTruthy();
  });

  it("renders drawer content in Arabic and English", async () => {
    setItems([informationalItem]);
    renderInbox("ar");

    await userEvent.click(screen.getByRole("button", { name: /تم تغيير خطة الاشتراك/ }));
    let drawer = await screen.findByRole("dialog");
    expect(within(drawer).getByText("تغيرت الخطة من starter إلى growth.")).toBeTruthy();
    expect(within(drawer).getByText("الفئة")).toBeTruthy();
    expect(within(drawer).getByText("الأولوية")).toBeTruthy();
    cleanup();

    setItems([englishInformational]);
    renderInbox("en");
    await userEvent.click(screen.getByRole("button", { name: /Subscription plan changed/ }));
    drawer = await screen.findByRole("dialog");
    expect(within(drawer).getByText("Category")).toBeTruthy();
    expect(within(drawer).getByText("Priority")).toBeTruthy();
    expect(within(drawer).getAllByRole("button", { name: "Close" }).length).toBeGreaterThan(0);
  });

  it("activates the focused notification with the keyboard", async () => {
    setItems([englishApproval]);
    renderInbox("en");

    const row = screen.getByRole("button", { name: /New approval request/ });
    row.focus();
    expect(document.activeElement).toBe(row);
    await userEvent.keyboard("{Enter}");

    await waitFor(() =>
      expect(h.push).toHaveBeenCalledWith("/system/approvals/instances/inst-1"),
    );
  });
});
