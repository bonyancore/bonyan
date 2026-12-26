import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

vi.mock("./api", () => ({
  getPaymentBatch: vi.fn().mockResolvedValue({
    id: "pb-1",
    batchNumber: "PB-1",
    projectId: "proj-1",
    currency: "SAR",
    status: "released",
    totalAmount: 1000,
    approvalInstanceId: "ap-1",
    submittedAt: "2026-12-18T10:00:00Z",
    approvedAt: "2026-12-18T11:00:00Z",
    releasedAt: "2026-12-18T12:00:00Z",
    cancelReason: null,
    payments: [
      {
        id: "pay-1",
        paymentNumber: "PAY-1",
        supplierId: "sup-1",
        projectId: "proj-1",
        scheduledDate: "2026-12-20",
        amount: 1000,
        currency: "SAR",
        method: "BankTransfer",
        status: "released",
        bankAccountId: null,
        bankName: "Bank",
        accountName: "Acct",
        maskedIban: "****1234",
        bankReference: "REF-1",
        executedDate: null,
        failureReason: null,
        reversalReason: null,
        allocations: [
          {
            invoiceId: "inv-1",
            purchaseOrderId: "po-1",
            cashAmount: 1000,
            paidExVatAmount: 900,
            settledFraction: 1,
            workPackageId: null,
          },
        ],
      },
    ],
  }),
  executePayment: vi.fn(),
  failPayment: vi.fn(),
  reversePayment: vi.fn(),
}));

vi.mock("@/features/tenancy", () => ({
  tenantQueryKey: (...args: unknown[]) => args,
}));

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: { user: { tenantId: string } }) => unknown) =>
    selector({ user: { tenantId: "t1" } }),
}));

vi.mock("@/features/authorization", () => ({
  PERMISSIONS: { PAYMENT_BATCH_VIEW: "pb:view", PAYMENT_BATCH_EXECUTE: "pb:exec" },
  useCan: () => true,
}));

vi.mock("@/i18n/navigation", () => ({
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => (
    <a href={href}>{children}</a>
  ),
}));

vi.mock("@/features/approvals/approval-bar", () => ({
  ApprovalBar: ({ instanceId }: { instanceId: string }) => (
    <a href={`/system/approvals/instances/${instanceId}`}>Open approval</a>
  ),
}));

import { PaymentBatchDetail } from "./payment-batch-detail";

describe("PaymentBatchDetail", () => {
  it("renders batch, approval link, and payment/po links", () => {
    const qc = new QueryClient();
    qc.setQueryData(["t1", "payment-batch", "pb-1"], {
      id: "pb-1",
      batchNumber: "PB-1",
      projectId: "proj-1",
      currency: "SAR",
      status: "released",
      totalAmount: 1000,
      approvalInstanceId: "ap-1",
      submittedAt: "2026-12-18T10:00:00Z",
      approvedAt: "2026-12-18T11:00:00Z",
      releasedAt: "2026-12-18T12:00:00Z",
      cancelReason: null,
      payments: [
        {
          id: "pay-1",
          paymentNumber: "PAY-1",
          supplierId: "sup-1",
          projectId: "proj-1",
          scheduledDate: "2026-12-20",
          amount: 1000,
          currency: "SAR",
          method: "BankTransfer",
          status: "released",
          bankAccountId: null,
          bankName: "Bank",
          accountName: "Acct",
          maskedIban: "****1234",
          bankReference: "REF-1",
          executedDate: null,
          failureReason: null,
          reversalReason: null,
          allocations: [
            {
              invoiceId: "inv-1",
              purchaseOrderId: "po-1",
              cashAmount: 1000,
              paidExVatAmount: 900,
              settledFraction: 1,
              workPackageId: null,
            },
          ],
        },
      ],
    });
    const html = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="en" messages={enMessages}>
          <PaymentBatchDetail batchId="pb-1" />
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );
    expect(html).toContain("PB-1");
    expect(html).toContain("/system/approvals/instances/ap-1");
    expect(html).toContain("/procurement/supplier-invoices/inv-1");
    expect(html).toContain("/procurement/purchase-orders/po-1");
    expect(html).toContain("REF-1");
  });
});

