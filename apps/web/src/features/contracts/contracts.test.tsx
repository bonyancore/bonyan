import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";
import arMessages from "../../../messages/ar.json";

const mockState = vi.hoisted(() => ({
  activeProjectId: "proj-1" as string | null,
  contracts: [] as unknown[],
  contract: undefined as unknown,
  versions: [] as unknown[],
  loading: false,
  error: null as unknown,
}));

vi.mock("./queries", () => ({
  useContracts: () => ({
    data: mockState.contracts,
    isLoading: mockState.loading,
    isError: Boolean(mockState.error),
    error: mockState.error,
    refetch: vi.fn(),
  }),
  useContract: () => ({
    data: mockState.contract,
    isLoading: mockState.loading,
    isError: Boolean(mockState.error),
    error: mockState.error,
    refetch: vi.fn(),
  }),
  useContractVersions: () => ({
    data: mockState.versions,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useBoqItems: () => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useContractPaymentApplications: () => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useMeasurementSheets: () => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useContractRetention: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  usePaymentApplication: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useContractAction: () => ({ mutate: vi.fn(), isPending: false }),
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({ activeProjectId: mockState.activeProjectId }),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: { id: "u1", tenantId: "t1", numerals: "western", locale: "en" },
    can: () => true,
  }),
}));

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  useSearchParams: () => new URLSearchParams(),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

import { ToastProvider } from "@/components/ui/toast";
import { ContractsManager } from "./components/contracts-manager";
import { ContractDetail } from "./components/contract-detail";

function render(node: React.ReactNode, locale: "en" | "ar" = "en") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider locale={locale} messages={locale === "ar" ? arMessages : enMessages}>
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

describe("ContractsManager", () => {
  it("renders contract rows", () => {
    mockState.activeProjectId = "proj-1";
    mockState.loading = false;
    mockState.error = null;
    mockState.contracts = [
      {
        id: "c1",
        contractNumber: "CON-001",
        projectId: "proj-1",
        clientPartyId: "party-1",
        title: "Main contract",
        contractType: "lump_sum",
        status: "active",
        currency: "SAR",
        originalContractValue: 1000,
        currentContractValue: 1200,
        signedDate: "2026-12-01",
        createdAt: "2026-12-01T00:00:00Z",
        rowVersion: 1,
      },
    ];
    const html = render(<ContractsManager />);
    expect(html).toContain("CON-001");
    expect(html).toContain("Main contract");
    expect(html).toContain("active");
  });

  it("shows empty state", () => {
    mockState.contracts = [];
    const html = render(<ContractsManager />);
    expect(html).toContain("No contracts");
  });
});

describe("ContractDetail", () => {
  it("renders contract detail and versions", () => {
    mockState.loading = false;
    mockState.error = null;
    mockState.contract = {
      id: "c1",
      contractNumber: "CON-001",
      projectId: "proj-1",
      clientPartyId: "party-1",
      title: "Main contract",
      contractType: "lump_sum",
      status: "active",
      currentVersionId: "v1",
      externalRef: null,
      currency: "SAR",
      signedDate: "2026-12-01",
      closedDate: null,
      originalContractValue: 1000,
      currentContractValue: 1200,
      importBatchId: null,
      currentVersion: null,
      versions: [
        {
          id: "v1",
          contractId: "c1",
          version: 1,
          supersedesId: null,
          isCurrent: true,
          changeReason: null,
          status: "signed",
          contractValue: 1200,
          startDate: "2026-12-01",
          completionDate: "2027-12-01",
          defectsLiabilityMonths: 12,
          paymentTermsDays: 30,
          applicationCycleDay: null,
          advancePct: null,
          advanceRecoveryPct: null,
          retentionPct: null,
          retentionCapPct: null,
          vatTaxCodeId: "00000000-0000-0000-0000-000000000000",
          vatRatePct: null,
          certificateRoundingScale: 0,
          latePenaltyPctPerWeek: null,
          latePenaltyCapPct: null,
          voCumulativeAlertPct: null,
          signedAt: null,
          signedBy: null,
          termsJson: null,
          rowVersion: 1,
        },
      ],
      rowVersion: 1,
    };
    mockState.versions = ((mockState.contract as { versions?: unknown[] })?.versions ?? []) as unknown[];
    const html = render(<ContractDetail id="c1" />);
    expect(html).toContain("CON-001");
    expect(html).toContain("Main contract");
    expect(html).toContain("v1");
  });
});