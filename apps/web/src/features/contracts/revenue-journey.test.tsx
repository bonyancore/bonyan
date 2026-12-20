import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

const mockState = vi.hoisted(() => ({
  contract: undefined as unknown,
  sheets: [] as unknown[],
  apps: [] as unknown[],
  app: undefined as unknown,
  retention: undefined as unknown,
  can: true,
}));

vi.mock("./queries", () => ({
  useContract: () => ({
    data: mockState.contract,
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
    data: mockState.apps,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  usePaymentApplication: () => ({
    data: mockState.app,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContractRetention: () => ({
    data: mockState.retention,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: { id: "u1", tenantId: "t1", numerals: "western", locale: "en" },
    can: () => mockState.can,
  }),
}));

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

import { RevenueJourney } from "./components/revenue-journey";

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

describe("RevenueJourney", () => {
  it("renders the full journey with source IDs, states, variance, retention, and history", () => {
    mockState.can = true;
    mockState.contract = {
      id: "c1",
      contractNumber: "CON-1",
      currency: "SAR",
      signedDate: "2026-01-01",
      currentVersionId: "v1",
    };
    mockState.sheets = [
      {
        id: "s1",
        sheetNumber: "MS-1",
        periodNo: 1,
        periodStart: "2026-01-01",
        periodEnd: "2026-01-31",
        status: "verified",
        verifiedBy: "user-1",
        verifiedAt: "2026-02-02T10:00:00Z",
        lockedByApplicationId: "app-1",
      },
    ];
    mockState.apps = [
      {
        id: "app-1",
        applicationNumber: "PA-001",
        revisionNo: 1,
        status: "certified",
        submittedAt: "2026-02-05T10:00:00Z",
      },
      {
        id: "app-0",
        applicationNumber: "PA-001",
        revisionNo: 0,
        status: "returned",
        submittedAt: "2026-02-01T10:00:00Z",
      },
    ];
    mockState.app = {
      id: "app-1",
      contractId: "c1",
      measurementSheetId: "s1",
      applicationNumber: "PA-001",
      revisionNo: 1,
      periodNo: 1,
      status: "certified",
      currency: "SAR",
      payableAmount: 945,
      retentionAmount: 10,
      calcFormulaVersion: "v1",
      calcAt: "2026-02-03T10:00:00Z",
      preparedBy: "user-1",
      reviewedBy: "user-2",
      reviewedAt: "2026-02-04T10:00:00Z",
      submittedBy: "user-2",
      submittedAt: "2026-02-05T10:00:00Z",
      submissionChannel: "portal",
      returnedReason: "Client asked for corrections",
      supersedesId: "app-0",
      receivableId: "rec-1",
      receivableReceived: false,
      receivedDate: "2026-03-05",
      receivedAmountBase: 400,
      collectionState: "partially_collected",
      lines: [
        { id: "line-1", boqItemId: "boq-1" },
      ],
      certificate: {
        id: "cert-1",
        certificateNumber: "CERT-1",
        externalRef: "CLIENT-REF-1",
        certifiedDate: "2026-02-20",
        receivedDate: "2026-02-22",
        certifiedRetention: 8,
        certifiedPayable: 900,
        differenceGross: 20,
        differencePayable: 45,
        differences: [{ id: "diff-1" }],
      },
    };
    mockState.retention = {
      contractId: "c1",
      currency: "SAR",
      totalHeld: 50000,
      currentBalance: 40000,
      stages: [],
      releases: [
        {
          id: "rel-1",
          releaseNumber: "REL-1",
          requestedAt: "2026-03-01T10:00:00Z",
          decidedAt: "2026-03-02T10:00:00Z",
          status: "approved",
          decisionReason: "Gate checked",
        },
      ],
      ledger: [
        {
          id: "led-1",
          contractId: "c1",
          entryType: "held",
          amount: 10,
          balanceAfter: 10,
          applicationId: "app-1",
          releaseId: null,
          entryDate: "2026-02-20",
          reversesEntryId: null,
          createdAt: "2026-02-20T10:00:00Z",
          createdBy: "user-1",
        },
      ],
    };

    const html = render(
      <RevenueJourney contractId="c1" measurementSheetId="s1" applicationId="app-1" />,
    );

    expect(html).toContain("Revenue journey");
    expect(html).toContain("Verified progress");
    expect(html).toContain("Measurement");
    expect(html).toContain("BOQ valuation");
    expect(html).toContain("Payment application");
    expect(html).toContain("Internal review");
    expect(html).toContain("Client certification");
    expect(html).toContain("Retention");
    expect(html).toContain("Receivable");
    expect(html).toContain("Collection");
    expect(html).toContain("s1");
    expect(html).toContain("app-1");
    expect(html).toContain("app-0");
    expect(html).toContain("cert-1");
    expect(html).toContain("MS-1");
    expect(html).toContain("PA-001");
    expect(html).toContain("CERT-1");
    expect(html).toContain("/contracts/c1/measurements/s1");
    expect(html).toContain("/contracts/payment-applications/app-1");
    expect(html).toContain("/contracts/payment-applications/app-0");
    expect(html).toContain("/contracts/c1/retention");
    expect(html).toContain("Returned for revision");
    expect(html).toContain("Partial certification or variance");
    expect(html).toContain("Ledger retention held for this application");
    expect(html).toContain("rec-1");
    expect(html).toContain("Partially collected");
    expect(html).toContain("/cash/receivables");
    expect(html).toContain("Collected amount");
    expect(html).not.toContain("The backend does not link a receivable to this certificate or application.");
    expect(html).toContain("Relevant event history");
    expect(html).toContain("Contract signed");
    expect(html).toContain("Client certified");
    expect(html).toContain("Retention release · REL-1");
    expect(html).toContain("A full audit history is not available from the backend.");
  });

  it("does not attach an unrelated contract application to a measurement sheet", () => {
    mockState.can = true;
    mockState.contract = {
      id: "c1",
      contractNumber: "CON-1",
      currency: "SAR",
      signedDate: null,
      currentVersionId: null,
    };
    mockState.sheets = [
      {
        id: "s1",
        sheetNumber: "MS-1",
        periodNo: 1,
        periodStart: "2026-01-01",
        periodEnd: "2026-01-31",
        status: "verified",
        verifiedBy: null,
        verifiedAt: null,
        lockedByApplicationId: null,
      },
    ];
    mockState.apps = [
      {
        id: "app-9",
        applicationNumber: "PA-009",
        revisionNo: 1,
        status: "certified",
        submittedAt: null,
      },
    ];
    mockState.app = undefined;
    mockState.retention = undefined;

    const html = render(<RevenueJourney contractId="c1" measurementSheetId="s1" />);
    expect(html).toContain("No payment application is linked to this measurement sheet yet.");
    expect(html).not.toContain("PA-009");
    expect(html).not.toContain("app-9");
  });

  it("shows not-applicable states when no records exist", () => {
    mockState.can = true;
    mockState.contract = {
      id: "c1",
      contractNumber: "CON-1",
      currency: "SAR",
      signedDate: null,
      currentVersionId: null,
    };
    mockState.sheets = [];
    mockState.apps = [];
    mockState.app = undefined;
    mockState.retention = undefined;

    const html = render(<RevenueJourney contractId="c1" />);
    expect(html).toContain("No measurement sheet exists for this contract.");
    expect(html).toContain("No payment application exists for this contract yet.");
    expect(html).toContain("Not applicable yet");
    expect(html).toContain("No history events are available from the backend.");
  });
});
