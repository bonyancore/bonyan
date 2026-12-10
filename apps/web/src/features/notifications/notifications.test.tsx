import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { afterEach, describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { fetchNotificationInbox } from "./api";
import { getSafeNotificationLink } from "./notification-link";

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
}));

vi.mock("./queries", () => ({
  useUnreadNotificationCount: () => ({ data: 1 }),
  useNotificationInbox: () => ({
    data: {
      pages: [
        {
          items: [
            {
              id: "n1",
              templateCode: "po_approval",
              category: "approval",
              title: "طلب اعتماد أمر شراء",
              body: "PO-1068 بانتظار قرارك",
              link: "/system/approvals/instances/inst-1",
              priority: "normal",
              isRead: false,
              isArchived: false,
              createdAt: new Date().toISOString(),
            },
          ],
          hasMore: true,
          nextCursorCreatedAt: "2026-12-10T00:00:00Z",
          nextCursorId: "n1",
        },
      ],
    },
    isLoading: false,
    isError: false,
    error: null,
    hasNextPage: true,
    isFetchingNextPage: false,
    fetchNextPage: vi.fn(),
    refetch: vi.fn(),
  }),
  useMarkNotificationRead: () => ({ mutate: vi.fn(), mutateAsync: vi.fn(), isPending: false }),
  useArchiveNotification: () => ({ mutate: vi.fn(), isPending: false }),
  useMarkAllNotificationsRead: () => ({ mutate: vi.fn(), isPending: false }),
  useNotificationPreferences: () => ({ data: [] }),
  useUpdateNotificationPreference: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useNotificationTemplates: () => ({ data: [] }),
}));

import { NotificationsInbox } from "./notifications-inbox";

describe("notifications", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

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

  it("renders Notification Center, inbox item, and preferences matrix in Arabic", () => {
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
  });
});
