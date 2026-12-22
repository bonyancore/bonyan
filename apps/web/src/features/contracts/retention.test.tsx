import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

const mockState = vi.hoisted(() => ({
  contract: undefined as unknown,
  retention: undefined as unknown,
  ledger: undefined as unknown,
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
  useContractRetention: () => ({
    data: mockState.retention,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContractRetentionLedger: () => ({
    data: mockState.ledger,
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useRetentionReleaseAction: () => ({ mutate: vi.fn(), isPending: false, error: null }),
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

import { RetentionWorkspace } from "./components/retention-workspace";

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

describe("RetentionWorkspace", () => {
  it("renders balances, gate conditions, pending requests, decisions, and release history", () => {
    mockState.can = true;
    mockState.contract = {
      id: "c1",
      contractNumber: "CON-1",
      title: "Tower contract",
      projectId: "proj-1",
    };
    mockState.ledger = [
      {
        id: "led-1",
        contractId: "c1",
        entryType: "held",
        amount: 10000,
        balanceAfter: 60000,
        applicationId: "app-1",
        releaseId: null,
        entryDate: "2026-01-31",
        reversesEntryId: null,
        createdAt: "2026-01-31T10:00:00Z",
        createdBy: "user-1",
      },
      {
        id: "led-2",
        contractId: "c1",
        entryType: "released",
        amount: 10000,
        balanceAfter: 50000,
        applicationId: null,
        releaseId: "rel-2",
        entryDate: "2026-02-01",
        reversesEntryId: null,
        createdAt: "2026-02-01T10:00:00Z",
        createdBy: "user-2",
      },
    ];
    mockState.retention = {
      contractId: "c1",
      projectId: "proj-1",
      currency: "SAR",
      totalHeld: 50000,
      totalReleased: 10000,
      currentBalance: 40000,
      stages: [
        {
          stage: "preliminary_handover",
          pct: 50,
          releasedAmount: 10000,
          releasableAmount: 15000,
          gateMet: true,
          openCriticalPunch: null,
          requiresNoOpenCriticalPunch: false,
          dlpMonthsAfter: null,
          handoverCompletedOn: "2026-01-15",
          dlpEligibleOn: null,
          activeReleaseId: "rel-2",
          activeReleaseStatus: "approved",
        },
        {
          stage: "final_handover",
          pct: 50,
          releasedAmount: 0,
          releasableAmount: 15000,
          gateMet: false,
          openCriticalPunch: 2,
          requiresNoOpenCriticalPunch: true,
          dlpMonthsAfter: 12,
          handoverCompletedOn: "2026-01-15",
          dlpEligibleOn: "2027-01-15",
          activeReleaseId: null,
          activeReleaseStatus: null,
        },
      ],
      releases: [
        {
          id: "rel-1",
          contractId: "c1",
          projectId: "proj-1",
          releaseNumber: "REL-001",
          stage: "final_handover",
          requestedAmount: 5000,
          approvedAmount: null,
          status: "requested",
          gateSnapshotJson: "{}",
          expectedReceiptDate: "2026-04-01",
          approvalInstanceId: null,
          requestedBy: "user-1",
          requestedAt: "2026-03-01T10:00:00Z",
          decidedBy: null,
          decidedAt: null,
          decisionReason: null,
          note: "Final request",
          rowVersion: 1,
          receivableId: null,
          receivableReceived: null,
          receivedDate: null,
          receivedAmountBase: null,
          collectionState: null,
        },
        {
          id: "rel-2",
          contractId: "c1",
          projectId: "proj-1",
          releaseNumber: "REL-002",
          stage: "preliminary_handover",
          requestedAmount: 10000,
          approvedAmount: 10000,
          status: "approved",
          gateSnapshotJson: "{}",
          expectedReceiptDate: "2026-02-01",
          approvalInstanceId: null,
          requestedBy: "user-1",
          requestedAt: "2026-01-20T10:00:00Z",
          decidedBy: "user-2",
          decidedAt: "2026-01-21T10:00:00Z",
          decisionReason: "Gate checked",
          note: null,
          rowVersion: 2,
          receivableId: "rec-1",
          receivableReceived: false,
          receivedDate: null,
          receivedAmountBase: null,
          collectionState: "outstanding",
        },
        {
          id: "rel-3",
          contractId: "c1",
          projectId: "proj-1",
          releaseNumber: "REL-003",
          stage: "final_handover",
          requestedAmount: 5000,
          approvedAmount: null,
          status: "rejected",
          gateSnapshotJson: "{}",
          expectedReceiptDate: "2026-03-01",
          approvalInstanceId: null,
          requestedBy: "user-1",
          requestedAt: "2026-02-10T10:00:00Z",
          decidedBy: "user-2",
          decidedAt: "2026-02-11T10:00:00Z",
          decisionReason: "Missing final handover",
          note: null,
          rowVersion: 2,
          receivableId: null,
          receivableReceived: null,
          receivedDate: null,
          receivedAmountBase: null,
          collectionState: null,
        },
      ],
    };

    const html = render(<RetentionWorkspace contractId="c1" />);
    expect(html).toContain("Retention register");
    expect(html).toContain("CON-1");
    expect(html).toContain("Total held");
    expect(html).toContain("Current balance");
    expect(html).toContain("Preliminary handover");
    expect(html).toContain("Gate not met");
    expect(html).toContain("Held: backend reports that the release gate is not met.");
    expect(html).toContain("Open critical punch items: 2");
    expect(html).toContain("DLP eligible on");
    expect(html).toContain("Request retention release");
    expect(html).toContain("Submit release request");
    expect(html).toContain("Pending release requests");
    expect(html).toContain("REL-001");
    expect(html).toContain("Approve release");
    expect(html).toContain("Reject release");
    expect(html).toContain("Cancel release");
    expect(html).toContain("Release history and decisions");
    expect(html).toContain("REL-002");
    expect(html).toContain("REL-003");
    expect(html).toContain("Missing final handover");
    expect(html).toContain("Gate checked");
    expect(html).toContain("Retention ledger");
    expect(html).toContain("app-1");
    expect(html).toContain("Held");
    expect(html).toContain("Released");
    expect(html).toContain("rec-1");
    expect(html).toContain("Outstanding");
    expect(html).toContain("Receivable and collection state come from the linked cash receivable.");
    expect(html).not.toContain("Held amounts by payment application or period are not available from the backend.");
    expect(html).toContain("Elapsed time alone does not make a stage releasable.");
  });
});
