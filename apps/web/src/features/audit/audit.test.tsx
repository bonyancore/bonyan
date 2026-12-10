import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { afterEach, describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { searchAuditLog } from "./api";

const mockAuthState = {
  user: {
    id: "u1",
    tenantId: "t1",
    email: "admin@bonyan.test",
    fullNameAr: "مدير",
    fullNameEn: "Admin",
    phone: null,
    jobTitle: null,
    status: "active",
    locale: "ar",
    numerals: "western",
    calendarPref: "gregorian",
    timeZone: "Africa/Cairo",
    mfaEnabled: false,
    lastLoginAt: null,
    roles: ["tenant_admin"],
    permissions: ["platform.audit.view", "platform.audit.verify", "platform.audit.view_record"],
  },
  effectivePermissions: [
    "platform.audit.view",
    "platform.audit.verify",
    "platform.audit.view_record",
  ],
  status: "authenticated" as const,
};

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: typeof mockAuthState) => unknown) => selector(mockAuthState),
}));

vi.mock("./queries", () => ({
  useAuditLog: () => ({
    data: {
      pages: [
        {
          items: [
            {
              id: "a1",
              chainSeq: 42,
              at: "2026-12-10T01:00:00Z",
              userId: "u1",
              actorType: "user",
              moduleCode: "platform",
              entityType: "approval_policy",
              entityId: "p1",
              projectId: null,
              action: "policy.created",
              changedFields: ["code", "minAmount"],
              before: null,
              after: '{"code":"PO-STD-100K"}',
              reason: "Initial setup",
              ip: "127.0.0.1",
              userAgent: "TestAgent",
              correlationId: "corr-1",
              hashVersion: 1,
            },
          ],
          hasMore: true,
          nextCursorAt: "2026-12-10T01:00:00Z",
          nextCursorId: "a1",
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
  useRecordAuditHistory: () => ({
    data: { pages: [] },
    isLoading: false,
    isError: false,
    error: null,
    hasNextPage: false,
    fetchNextPage: vi.fn(),
  }),
  useVerifyAuditChain: () => ({ mutateAsync: vi.fn(), isPending: false }),
}));

import { AuditLogAdmin } from "./audit-log-admin";
import { RecordHistoryLink } from "./record-history-link";

describe("audit", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("sends both cursorAt and cursorId together when paginating", async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          items: [],
          hasMore: false,
          nextCursorAt: null,
          nextCursorId: null,
        }),
        { status: 200, headers: { "content-type": "application/json" } },
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await searchAuditLog(
      { entityType: "role" },
      { cursorAt: "2026-12-10T00:00:00Z", cursorId: "a1" },
    );

    const [url] = fetchMock.mock.calls[0];
    expect(String(url)).toContain("cursorAt=2026-12-10T00%3A00%3A00Z");
    expect(String(url)).toContain("cursorId=a1");
  });

  it("renders AuditLogAdmin and RecordHistoryLink in Arabic and English", () => {
    const qc = new QueryClient();
    const arHtml = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="ar" messages={arMessages}>
          <AuditLogAdmin />
          <RecordHistoryLink entityType="purchase_order" entityId="po-1" />
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );

    expect(arHtml).toContain("سجل التدقيق");
    expect(arHtml).toContain("تحقق من السلسلة");
    expect(arHtml).toContain("policy.created");

    const enHtml = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="en" messages={enMessages}>
          <AuditLogAdmin />
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );
    expect(enHtml).toContain("Audit Log");
    expect(enHtml).toContain("Verify chain");
  });
});
