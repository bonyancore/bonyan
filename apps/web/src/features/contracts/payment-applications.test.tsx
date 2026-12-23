import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

const mockState = vi.hoisted(() => ({
  applications: [] as unknown[],
  application: undefined as unknown,
  readiness: undefined as unknown,
  boq: [] as unknown[],
  contracts: [] as unknown[],
  sheets: [] as unknown[],
  searchParams: null as URLSearchParams | null,
}));

vi.mock("./queries", () => ({
  usePaymentApplications: () => ({
    data: mockState.applications,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  usePaymentApplication: () => ({
    data: mockState.application,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  usePaymentApplicationHistory: () => ({
    data: [],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  usePaymentApplicationReadiness: () => ({
    data: mockState.readiness,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useBoqItems: () => ({
    data: mockState.boq,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContracts: () => ({
    data: mockState.contracts,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useMeasurementSheets: () => ({
    data: mockState.sheets,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContractPaymentApplications: () => ({
    data: mockState.applications,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContractRetention: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useCreatePaymentApplication: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  useUpdatePaymentApplicationHeader: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  useReplacePaymentApplicationDeductions: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  useRecalculatePaymentApplication: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  usePaymentApplicationAction: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  useRecordPaymentApplicationCertification: () => ({ mutate: vi.fn(), isPending: false, error: null }),
  useContract: () => ({
    data: { id: "c1", contractNumber: "CON-1", currentVersion: null },
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
}));

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({ activeProjectId: "proj-1" }),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: { id: "u1", tenantId: "t1", numerals: "western", locale: "en" },
    can: () => true,
  }),
}));

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  useSearchParams: () => mockState.searchParams ?? new URLSearchParams(),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

import { PaymentApplicationsManager } from "./components/payment-applications-manager";
import { PaymentApplicationDetail } from "./components/payment-application-detail";
import { PaymentApplicationCreate } from "./components/payment-application-create";

function render(node: React.ReactNode) {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider locale="en" messages={enMessages}>
        {node}
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

describe("PaymentApplicationsManager", () => {
  it("renders payment application rows with amounts and next action", () => {
    mockState.applications = [
      {
        id: "app-1",
        contractId: "c1",
        projectId: "proj-1",
        applicationNumber: "PA-001",
        revisionNo: 0,
        periodNo: 1,
        periodStart: "2026-01-01",
        periodEnd: "2026-01-31",
        status: "submitted",
        currency: "SAR",
        grossAmount: 1000,
        netAmount: 900,
        payableAmount: 945,
        submittedAt: "2026-02-01T10:00:00Z",
        expectedCertificationDate: "2026-02-15",
        rowVersion: 1,
      },
    ];
    const html = render(<PaymentApplicationsManager />);
    expect(html).toContain("PA-001");
    expect(html).toContain("Revision 0");
    expect(html).toContain("SAR");
    expect(html).toContain("Record certification");
    expect(html).toContain("Open application");
    expect(html).toContain("Not certified");
    expect(html).toContain("Not paid");
  });

  it("shows certified and partially paid states from status", () => {
    mockState.applications = [
      {
        id: "app-2",
        contractId: "c1",
        projectId: "proj-1",
        applicationNumber: "PA-002",
        revisionNo: 0,
        periodNo: 2,
        periodStart: "2026-02-01",
        periodEnd: "2026-02-28",
        status: "partially_collected",
        currency: "SAR",
        grossAmount: 2000,
        netAmount: 1900,
        payableAmount: 1995,
        submittedAt: "2026-03-01T10:00:00Z",
        expectedCertificationDate: "2026-03-15",
        rowVersion: 1,
      },
    ];
    const html = render(<PaymentApplicationsManager />);
    expect(html).toContain("Certified");
    expect(html).toContain("Partially paid");
  });

  it("shows empty state", () => {
    mockState.applications = [];
    const html = render(<PaymentApplicationsManager />);
    expect(html).toContain("No payment applications");
  });
});

describe("PaymentApplicationDetail", () => {
  it("renders application details and lines", () => {
    mockState.application = {
      id: "app-1",
      contractId: "c1",
      projectId: "proj-1",
      applicationNumber: "PA-001",
      revisionNo: 0,
      periodNo: 1,
      measurementSheetId: "s1",
      periodStart: "2026-01-01",
      periodEnd: "2026-01-31",
      status: "submitted",
      currency: "SAR",
      grossAmount: 1000,
      netAmount: 900,
      payableAmount: 945,
      submittedAt: "2026-02-01T10:00:00Z",
      expectedCertificationDate: "2026-02-15",
      rowVersion: 1,
      deductionsTotal: 50,
      retentionAmount: 10,
      advanceRecoveryAmount: 5,
      vatAmount: 45,
      preparedBy: "user-1",
      returnedReason: null,
      lines: [
        {
          id: "line-1",
          applicationId: "app-1",
          boqItemId: "boq-1",
          workPackageId: "wp-1",
          unitCode: "m3",
          previousQty: 1,
          currentQty: 2,
          cumulativeQty: 3,
          rate: 100,
          previousAmount: 100,
          currentAmount: 200,
          cumulativeAmount: 300,
          boqQty: 10,
          overBoq: false,
          progressVerified: true,
        },
      ],
      deductions: [],
      certificate: {
        id: "cert-1",
        applicationId: "app-1",
        contractId: "c1",
        projectId: "proj-1",
        certificateNumber: "CERT-1",
        externalRef: "CLIENT-REF-1",
        certifiedDate: "2026-02-20",
        receivedDate: "2026-02-22",
        dueDate: "2026-03-22",
        certifiedWorkTotal: 1000,
        certifiedVariationTotal: 0,
        certifiedGross: 980,
        certifiedAdvanceRecovery: 0,
        certifiedRetention: 10,
        certifiedDeductions: 50,
        certifiedNet: 900,
        certifiedVat: 45,
        certifiedPayable: 945,
        differenceGross: 20,
        differencePayable: 10,
        certifiedPdfFileId: null,
        recordedBy: "user-2",
        differences: [],
      },
    };
    const html = render(<PaymentApplicationDetail id="app-1" />);
    expect(html).toContain("PA-001");
    expect(html).toContain("CON-1");
    expect(html).toContain("Lines");
    expect(html).toContain("m3");
    expect(html).toContain("No deductions");
    expect(html).toContain("Deductions total");
    expect(html).toContain("Payment states");
    expect(html).toContain("CERT-1");
    expect(html).toContain("Client certification");
    expect(html).toContain("No cash receivable is linked to this application yet.");
    expect(html).toContain("Application history");
    expect(html).toContain("No history entries recorded yet.");
    expect(html).toContain("Amounts calculated by backend");
    expect(html).toContain("Previous certified gross");
    expect(html).toContain("Open measurement sheet");
    expect(html).toContain("Submitted snapshot");
    expect(html).toContain("Record client return");
    expect(html).toContain("Record client certification");
    expect(html).toContain("Add difference");
    expect(html).toContain("Submitted, certified, and collected amounts");
    expect(html).toContain("Variance");
    expect(html).toContain("Collected amount");
    expect(html).toContain("Recorded by");
    expect(html).toContain("A positive difference means the client certified less than the submitted amount.");
  });

  it("renders draft readiness and editing controls", () => {
    mockState.application = {
      id: "app-draft",
      contractId: "c1",
      projectId: "proj-1",
      applicationNumber: "PA-003",
      revisionNo: 0,
      periodNo: 1,
      measurementSheetId: "s1",
      periodStart: "2026-03-01",
      periodEnd: "2026-03-31",
      status: "draft",
      currency: "SAR",
      grossAmount: 1000,
      netAmount: 900,
      payableAmount: 945,
      submittedAt: null,
      expectedCertificationDate: null,
      rowVersion: 2,
      deductionsTotal: 0,
      retentionAmount: 0,
      advanceRecoveryAmount: 0,
      vatAmount: 45,
      preparedBy: "user-1",
      returnedReason: null,
      lines: [],
      deductions: [],
      certificate: null,
    };
    mockState.readiness = {
      unverifiedLineIds: ["line-1"],
      overBoqLineIds: [],
      isOverBoqAcknowledged: false,
      isReadyForReview: false,
    };
    const html = render(<PaymentApplicationDetail id="app-draft" />);
    expect(html).toContain("Draft application");
    expect(html).toContain("1 line has unverified progress");
    expect(html).toContain("Not ready for internal review.");
    expect(html).toContain("Save header");
    expect(html).toContain("Save deductions");
    expect(html).toContain("Request internal review");
  });
});

describe("PaymentApplicationCreate", () => {
  it("renders eligible contracts and verified sheets", () => {
    mockState.searchParams = new URLSearchParams("contractId=c1");
    mockState.contracts = [
      {
        id: "c1",
        contractNumber: "CON-1",
        title: "Tower contract",
        status: "active",
      },
    ];
    mockState.sheets = [
      {
        id: "s1",
        sheetNumber: "MS-1",
        periodNo: 1,
        periodStart: "2026-01-01",
        periodEnd: "2026-01-31",
        status: "verified",
        lockedByApplicationId: null,
      },
    ];
    const html = render(<PaymentApplicationCreate />);
    expect(html).toContain("New payment application");
    expect(html).toContain("CON-1");
    expect(html).toContain("Tower contract");
    expect(html).toContain("MS-1");
    expect(html).toContain("Create draft");
    expect(html).toContain("Add deduction");
  });
});
