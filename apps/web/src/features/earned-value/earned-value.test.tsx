import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import type { EarnedValueView as EarnedValueData } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  evData: undefined as EarnedValueData | undefined,
}));

vi.mock("./queries", () => ({
  useEarnedValue: () => ({
    data: mockState.evData,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useEarnedValueSCurve: () => ({
    data: { points: [] },
    isLoading: false,
    isError: false,
  }),
  useEarnedValueSnapshots: () => ({
    data: [],
    isLoading: false,
  }),
  useCreateEarnedValueSnapshot: () => ({
    mutate: vi.fn(),
    isPending: false,
  }),
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "proj-1",
    activeProject: { id: "proj-1", contractCurrency: "SAR" },
  }),
}));

vi.mock("@/features/work-packages/queries", () => ({
  useAllProjectWorkPackages: () => ({ data: [] }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
  usePathname: () => "/cost/earned-value",
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
}));

vi.mock("@/features/authorization", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/features/authorization")>();
  return {
    ...actual,
    useCan: (permission: string) => mockState.permissions.includes(permission),
  };
});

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

import { EarnedValueView } from "./components/earned-value-view";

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

const sampleEv: EarnedValueData = {
  projectId: "proj-1",
  workPackageId: null,
  statusDate: "2026-12-16",
  formulaVersion: "ev-v1",
  budgetId: "bud-1",
  budgetVersion: 1,
  currency: "SAR",
  bac: 100000,
  plannedPercent: null,
  actualPercent: 25,
  accruedCost: 0,
  pv: null,
  ev: 25000,
  cv: 25000,
  sv: null,
  cpi: null,
  spi: null,
  missingInputs: ["schedule_baseline"],
};

describe("EarnedValueView", () => {
  it("distinguishes unavailable null metrics from zero and shows missingInputs notice", () => {
    mockState.permissions = [
      PERMISSIONS.COST_BUDGET_VIEW,
      PERMISSIONS.COST_BUDGET_VIEW_AMOUNTS,
    ];
    mockState.evData = sampleEv;

    const html = renderApp(<EarnedValueView />);
    expect(html).toContain("schedule_baseline");
    expect(html).toContain("Unavailable");
    expect(html).toContain("25,000");
  });

  it("renders Arabic labels", () => {
    mockState.permissions = [
      PERMISSIONS.COST_BUDGET_VIEW,
      PERMISSIONS.COST_BUDGET_VIEW_AMOUNTS,
    ];
    mockState.evData = sampleEv;

    const html = renderApp(<EarnedValueView />, "ar");
    expect(html).toContain("القيمة المكتسبة والأداء");
    expect(html).toContain("غير متاح");
  });

  it("denies access without cost.budget.view", () => {
    mockState.permissions = [];
    const html = renderApp(<EarnedValueView />);
    expect(html).toContain("You do not have permission to view earned value.");
  });
});
