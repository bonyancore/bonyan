import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

vi.mock("./queries", () => ({
  useContract: () => ({
    data: { id: "c1", contractNumber: "CON-1", projectId: "proj-1" },
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useMeasurementSheets: () => ({
    data: [{ id: "s1", sheetNumber: "MS-1", status: "draft", periodStart: "2026-01-01", periodEnd: "2026-01-31", lockedByApplicationId: null }],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useMeasurementLines: () => ({
    data: [
      {
        id: "l1",
        sheetId: "s1",
        boqItemId: "b1",
        itemNo: "1.1",
        descriptionAr: "وصف",
        descriptionEn: "Description",
        unitCode: "m3",
        previousQty: 1.5,
        currentQty: 2.25,
        cumulativeQty: 3.75,
        suggestedQty: 2.0,
        sourceFactIds: ["f1"],
        isCorrection: false,
        correctionReason: null,
        isVerified: false,
        overBoq: false,
        notes: null,
        rowVersion: 1,
      },
    ],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useMeasurementSheetRevisions: () => ({
    data: [{ id: "rev-1", sheetId: "s1", action: "created", actorId: "u1", occurredAt: "2026-01-01T10:00:00Z", previousStatus: null, newStatus: "draft", details: null }],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useContractPaymentApplications: () => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useContractRetention: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  usePaymentApplication: () => ({ data: undefined, isLoading: false, isError: false, error: null, refetch: vi.fn() }),
  useUpdateMeasurementLine: () => ({ mutate: vi.fn(), isPending: false }),
  useVerifyMeasurementSheet: () => ({ mutate: vi.fn(), isPending: false }),
  useReopenMeasurementSheet: () => ({ mutate: vi.fn(), isPending: false }),
  useApplyMeasurementSuggestions: () => ({ mutate: vi.fn(), isPending: false }),
  useVerifyMeasurementLine: () => ({ mutate: vi.fn(), isPending: false }),
  useMeasurementSheetRevisions: () => ({ data: [], isLoading: false, isError: false, error: null, refetch: vi.fn() }),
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
  useSearchParams: () => new URLSearchParams(),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

import { MeasurementSheetDetail } from "./components/measurement-sheet-detail";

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

describe("MeasurementSheetDetail", () => {
  it("renders quantities with formatting and verification actions", () => {
    const html = render(<MeasurementSheetDetail contractId="c1" sheetId="s1" />);
    expect(html).toContain("2.25");
    expect(html).toContain("3.75");
    expect(html).toContain("Verify sheet");
    expect(html).toContain("Revision history");
    expect(html).toContain("created");
  });
});