import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { ApiError } from "@/lib/api/client";

vi.mock("./queries", () => ({
  useApprovalPolicies: vi.fn(),
  useApprovalInstance: vi.fn(),
  useApprovalDecisions: vi.fn(() => ({ data: [], isLoading: false })),
}));

vi.mock("@/i18n/navigation", () => ({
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
      "platform.approval_policy.manage",
      "platform.approval.view_all",
      "platform.approval.decide",
    ],
  },
  effectivePermissions: [
    "platform.approval_policy.view",
    "platform.approval_policy.manage",
    "platform.approval.view_all",
    "platform.approval.decide",
  ],
  status: "authenticated" as const,
};

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: typeof mockAuthState) => unknown) => selector(mockAuthState),
}));

vi.mock("./mutations", () => ({
  useCreateApprovalPolicy: () => ({ mutateAsync: vi.fn(), isPending: false, resetIdempotencyKey: vi.fn() }),
  useSimulateApprovalPolicy: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useDecideApproval: () => ({ mutateAsync: vi.fn(), isPending: false }),
}));

vi.mock("@tanstack/react-query", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@tanstack/react-query")>();
  return {
    ...actual,
    useQuery: () => ({ data: [], isLoading: false }),
  };
});

import { useApprovalInstance, useApprovalPolicies } from "./queries";
import { ApprovalsPolicies } from "./approvals-policies";
import { ApprovalDecision } from "./approval-decision";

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

describe("Approvals screens", () => {
  it("renders grouped active and draft policy cards without unsupported Complete/Edit buttons", () => {
    vi.mocked(useApprovalPolicies).mockReturnValue({
      data: [
        {
          id: "p1",
          code: "PO-STD-100K",
          recordType: "purchase_order",
          minAmount: 0,
          maxAmount: 100000,
          currency: "SAR",
          projectId: null,
          trade: null,
          priority: 10,
          isActive: true,
          effectiveFrom: "2026-01-01",
          effectiveTo: null,
          version: 1,
          steps: [{ order: 1, approverSource: "project_manager", approverIds: [], limitAmount: null }],
        },
        {
          id: "p2",
          code: "PO-HIGH",
          recordType: "purchase_order",
          minAmount: 500000,
          maxAmount: null,
          currency: "SAR",
          projectId: null,
          trade: null,
          priority: 20,
          isActive: false,
          effectiveFrom: "2026-01-01",
          effectiveTo: null,
          version: 1,
          steps: [],
        },
      ],
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalPolicies>);

    const html = renderApp(<ApprovalsPolicies />, "ar");
    expect(html).toContain("سياسات الاعتماد");
    expect(html).toContain("السياسات المفعّلة");
    expect(html).toContain("المسودات");
    expect(html).toContain("أوامر الشراء حتى 100,000");
    expect(html).toContain("يعتمدها مدير المشروع. خطوة واحدة.");
    expect(html).toContain("أوامر الشراء فوق 500,000");
    expect(html).toContain("عدد الخطوات لم يُحسم بعد.");
    expect(html).not.toContain("أكمل");
    expect(html).toContain("اختبر سيناريو");
  });

  it("renders empty and error states for ApprovalsPolicies", () => {
    vi.mocked(useApprovalPolicies).mockReturnValue({
      data: [],
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalPolicies>);

    const emptyHtml = renderApp(<ApprovalsPolicies />, "en");
    expect(emptyHtml).toContain("No approval policies yet");

    vi.mocked(useApprovalPolicies).mockReturnValue({
      data: [],
      isLoading: false,
      isError: true,
      error: new Error("fail"),
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalPolicies>);

    const errHtml = renderApp(<ApprovalsPolicies />, "en");
    expect(errHtml).toContain('role="alert"');
  });

  it("renders self-approval warning and hides decision controls when requester is current user", () => {
    vi.mocked(useApprovalInstance).mockReturnValue({
      data: {
        id: "inst-1",
        recordType: "purchase_order",
        recordId: "rec-1",
        projectId: null,
        amount: 45000,
        currency: "SAR",
        status: "Pending",
        requestedBy: "u1",
        policyCode: "PO-STD-100K",
        policyVersion: 1,
        rowVersion: 3,
        requestedAt: "2026-12-01T10:00:00Z",
        approverIds: ["u2"],
        activeStepStatus: "Pending",
      },
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalInstance>);

    const html = renderApp(<ApprovalDecision instanceId="inst-1" />, "ar");
    expect(html).toContain("طلب اعتماد");
    expect(html).toContain("PO-STD-100K v1");
    expect(html).toContain("لا يمكن للمنشئ اعتماد طلبه بنفسه.");
    expect(html).toContain("بانتظار الاعتماد");
    expect(html).not.toContain("approval-comment");
  });

  it("renders friendly message on 403 for approver", () => {
    vi.mocked(useApprovalInstance).mockReturnValue({
      data: undefined,
      isLoading: false,
      isError: true,
      error: new ApiError(403, { title: "Forbidden", status: 403 }),
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalInstance>);

    const html = renderApp(<ApprovalDecision instanceId="inst-403" />, "en");
    expect(html).toContain("You are an approver, but the server does not yet allow you to open this request.");
  });

  it("shows decision controls only when user is an assigned pending approver", () => {
    vi.mocked(useApprovalInstance).mockReturnValue({
      data: {
        id: "inst-2",
        recordType: "purchase_order",
        recordId: "rec-2",
        projectId: null,
        amount: 45000,
        currency: "SAR",
        status: "Pending",
        requestedBy: "u9",
        policyCode: "PO-STD-100K",
        policyVersion: 1,
        rowVersion: 1,
        requestedAt: "2026-12-01T10:00:00Z",
        approverIds: ["u1"],
        activeStepStatus: "Pending",
      },
      isLoading: false,
      isError: false,
      error: null,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useApprovalInstance>);

    const html = renderApp(<ApprovalDecision instanceId="inst-2" />, "en");
    expect(html).toContain("approval-comment");
    expect(html).toContain("Approve");
    expect(html).toContain("Reject");
  });
});
