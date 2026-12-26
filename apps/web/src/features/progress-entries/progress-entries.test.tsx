import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import type { ProgressEntry } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  entries: [] as ProgressEntry[],
  queue: [] as ProgressEntry[],
}));

vi.mock("./queries", () => ({
  useProgressEntries: () => ({
    data: mockState.entries,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useProgressVerificationQueue: () => ({
    data: mockState.queue,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useCreateProgressEntry: () => ({ mutate: vi.fn(), isPending: false }),
  useVerifyProgressEntry: () => ({ mutate: vi.fn(), isPending: false }),
  useRejectProgressEntry: () => ({ mutate: vi.fn(), isPending: false }),
  useBulkVerifyProgressEntries: () => ({ mutate: vi.fn(), isPending: false }),
  useCorrectProgressEntry: () => ({ mutate: vi.fn(), isPending: false }),
}));

vi.mock("@/features/schedule/queries", () => ({
  useProjectSchedule: () => ({ data: { activities: [] } }),
}));

vi.mock("@/features/authorization", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/features/authorization")>();
  return {
    ...actual,
    useCan: (permission: string) => mockState.permissions.includes(permission),
  };
});

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "proj-1",
    activeProject: { id: "proj-1" },
  }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
  usePathname: () => "/site/progress",
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: {
      id: "u1",
      tenantId: "t1",
      numerals: "western",
      locale: "en",
      permissions: mockState.permissions,
    },
    can: (permission: string) => mockState.permissions.includes(permission),
  }),
}));

import { ProgressEntriesView } from "./components/progress-entries-view";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "en") {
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

const sampleEntry: ProgressEntry = {
  id: "pe-1",
  entryNo: "PRG-001",
  projectId: "proj-1",
  workPackageId: "wp-1",
  activityId: "act-1",
  zoneId: null,
  entryDate: "2026-12-16",
  method: "quantity",
  quantityDone: 50,
  cumulativeQuantity: 50,
  unitCode: "M3",
  reportedPct: 40,
  verifiedQty: null,
  verifiedPct: null,
  status: "submitted",
  enteredBy: "u1",
  verifiedBy: null,
  reason: null,
  version: 1,
  rowVersion: 1,
};

describe("ProgressEntriesView", () => {
  it("distinguishes reported progress from pending verification and gates Verify action", () => {
    mockState.permissions = [
      PERMISSIONS.PLANNING_PROGRESS_VIEW,
      PERMISSIONS.PLANNING_PROGRESS_VERIFY,
    ];
    mockState.entries = [sampleEntry];
    mockState.queue = [sampleEntry];

    const html = renderApp(<ProgressEntriesView />);
    expect(html).toContain("PRG-001");
    expect(html).toContain("Pending verification");
    expect(html).toContain("Verification queue (1)");
  });

  it("hides verification queue and Verify buttons without verify permission", () => {
    mockState.permissions = [PERMISSIONS.PLANNING_PROGRESS_VIEW];
    mockState.entries = [sampleEntry];

    const html = renderApp(<ProgressEntriesView />);
    expect(html).not.toContain("Verification queue");
  });

  it("renders Arabic labels", () => {
    mockState.permissions = [PERMISSIONS.PLANNING_PROGRESS_VIEW];
    mockState.entries = [sampleEntry];

    const html = renderApp(<ProgressEntriesView />, "ar");
    expect(html).toContain("تقدم الأعمال والتحقق");
    expect(html).toContain("بانتظار التحقق");
  });
});
