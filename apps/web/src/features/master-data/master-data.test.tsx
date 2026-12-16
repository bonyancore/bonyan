import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import { sourceHrefForApproval } from "@/features/approvals/approvals-queue";
import type { MaterialSummary, PartySummary } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  materials: [] as MaterialSummary[],
  parties: [] as PartySummary[],
}));

vi.mock("./queries", () => ({
  useMaterials: () => ({
    data: { data: mockState.materials },
    isLoading: false,
    isError: false,
    error: null,
  }),
  useParties: () => ({
    data: { data: mockState.parties },
    isLoading: false,
    isError: false,
    error: null,
  }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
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

import { MaterialsView } from "./components/materials-view";
import { PartiesView } from "./components/parties-view";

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

describe("Phase 5 Master Data & Approvals", () => {
  it("resolves approval source links for procurement and cost records", () => {
    expect(sourceHrefForApproval("procurement.purchase_order", "po-1")).toBe(
      "/procurement/purchase-orders/po-1",
    );
    expect(sourceHrefForApproval("procurement.purchase_request", "purchase-request-1")).toBe(
      "/procurement/purchase-requests/purchase-request-1",
    );
    expect(sourceHrefForApproval("cost.budget", "bud-1")).toBe("/cost/budgets");
    expect(sourceHrefForApproval("unknown.type", "x")).toBeNull();
  });

  it("renders MaterialsView with permission-gated Approve action", () => {
    mockState.permissions = [
      PERMISSIONS.CORE_MATERIAL_VIEW,
      PERMISSIONS.CORE_MATERIAL_APPROVE,
    ];
    mockState.materials = [
      {
        id: "mat-1",
        code: "MAT-001",
        categoryId: "cat-1",
        nameAr: "أسمنت",
        nameEn: "Portland Cement",
        baseUnitCode: "TON",
        defaultPurchaseUnitCode: null,
        status: "draft",
        validityDays: 365,
        isStandard: true,
        rowVersion: 1,
      },
    ];

    const html = renderApp(<MaterialsView />);
    expect(html).toContain("MAT-001");
    expect(html).toContain("Portland Cement");
    expect(html).toContain("Approve");
  });

  it("renders PartiesView in Arabic and gates Create/Block actions", () => {
    mockState.permissions = [PERMISSIONS.CORE_PARTY_VIEW];
    mockState.parties = [
      {
        id: "pty-1",
        partyNo: "PTY-001",
        nameAr: "شركة النيل",
        nameEn: "Nile Co",
        partyKind: "company",
        status: "active",
        countryCode: "EG",
        city: "Cairo",
        governorate: null,
        ratingScore: null,
        roles: [{ id: "r1", role: "customer", qualificationStatus: "qualified", qualifiedUntil: null }],
        rowVersion: 1,
      },
    ];

    const html = renderApp(<PartiesView />, "ar");
    expect(html).toContain("الأطراف والعملاء");
    expect(html).toContain("شركة النيل");
    expect(html).not.toContain("طرف جديد");
  });
});
