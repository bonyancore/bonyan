import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider, useQuery } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";

vi.mock("@/i18n/navigation", () => ({
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => (
    <a href={href}>{children}</a>
  ),
  useRouter: () => ({ back: vi.fn(), replace: vi.fn() }),
}));

const mockAuthState = {
  user: {
    id: "u1",
    tenantId: "t1",
    email: "pm@bonyan.test",
    fullNameAr: "مدير",
    fullNameEn: "PM",
    phone: null,
    jobTitle: null,
    status: "active",
    locale: "ar",
    numerals: "western",
    calendarPref: "gregorian",
    timeZone: "Africa/Cairo",
    mfaEnabled: false,
    lastLoginAt: null,
    roles: ["project_manager"],
    permissions: [
      "platform.approval_policy.view",
      "platform.approval.decide",
      "reporting.approval_backlog.view",
    ],
  },
  effectivePermissions: [
    "platform.approval_policy.view",
    "platform.approval.decide",
    "reporting.approval_backlog.view",
  ],
  status: "authenticated" as const,
};

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: typeof mockAuthState) => unknown) => selector(mockAuthState),
}));

vi.mock("@/features/tenancy", () => ({
  tenantQueryKey: (...args: unknown[]) => args,
}));

vi.mock("@tanstack/react-query", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@tanstack/react-query")>();
  return {
    ...actual,
    useQuery: vi.fn(() => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() })),
  };
});

vi.mock("./api", () => ({
  listApprovalBacklog: vi.fn(),
}));

import { ApprovalsQueue } from "./approvals-queue";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "ar") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider
        locale={locale}
        messages={locale === "ar" ? arMessages : enMessages}
      >
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

describe("ApprovalsQueue", () => {
  it("renders empty state when there are no pending approvals", () => {
    const html = renderApp(<ApprovalsQueue />, "en");
    expect(html).toContain("No pending approvals.");
  });

  it("renders a pending approval row with a link to the instance", () => {
    vi.mocked(useQuery).mockReturnValue({
      data: [
        {
          instanceId: "inst-1",
          recordType: "procurement.purchase_order",
          recordId: "rec-1",
          projectId: "proj-1",
          amount: 1000,
          currency: "USD",
          requestedBy: "u2",
          requestedAt: "2026-12-01T10:00:00Z",
          approverIds: ["u1"],
          waitingHours: 5,
          isOverdue: false,
        },
      ],
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useQuery>);

    const html = renderApp(<ApprovalsQueue />, "en");
    expect(html).toContain("purchase_order");
    expect(html).toContain("1,000");
    expect(html).toContain("5 h waiting");
    expect(html).toContain("/system/approvals/instances/inst-1");
  });
});
