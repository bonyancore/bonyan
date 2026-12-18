import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import enMessages from "../../../messages/en.json";

vi.mock("./api", () => ({
  getGoodsReceipt: vi.fn().mockResolvedValue({
    id: "gr-1",
    grnNumber: "GRN-1",
    clientRef: "c1",
    projectId: "proj-1",
    purchaseOrderId: "po-1",
    purchaseOrderVersionId: "v1",
    supplierId: "sup-1",
    status: "Posted",
    receiptDate: "2026-12-18",
    deliveryNoteNo: null,
    vehicleRef: null,
    receivedBy: "u1",
    reversalReason: null,
    rowVersion: 1,
    lines: [
      {
        id: "l1",
        lineNo: 1,
        purchaseOrderLineId: "pol-1",
        purchaseOrderLineNo: 1,
        deliveredQty: 10,
        acceptedQty: 8,
        rejectedQty: 2,
        unitCode: "EA",
        originalUnitCode: null,
        condition: "Good",
        rejectionReason: "damaged",
        toleranceDecision: "accepted",
        batchRef: null,
        expiryDate: null,
        note: null,
      },
    ],
    attachments: [],
  }),
}));

vi.mock("@/features/purchase-orders/api", () => ({
  getPurchaseOrder: vi.fn().mockResolvedValue({
    data: { poNumber: "PO-1", supplierId: "sup-1" },
  }),
  listSuppliers: vi.fn().mockResolvedValue({
    data: [{ partyId: "sup-1", nameEn: "Supplier One", nameAr: null }],
  }),
}));

vi.mock("@/features/tenancy", () => ({
  tenantQueryKey: (...args: unknown[]) => args,
}));

vi.mock("@/features/auth/store", () => ({
  useAuthStore: (selector: (s: { user: { tenantId: string } }) => unknown) =>
    selector({ user: { tenantId: "t1" } }),
}));

vi.mock("@/features/authorization", () => ({
  PERMISSIONS: { GOODS_RECEIPT_VIEW: "gr:view", FILE_VIEW: "file:view" },
  useCan: () => true,
}));

vi.mock("@/lib/api/files", () => ({
  getFileDownloadUrl: vi.fn(),
}));

vi.mock("@/i18n/navigation", () => ({
  Link: ({ href, children }: { href: string; children: React.ReactNode }) => (
    <a href={href}>{children}</a>
  ),
}));

import { GoodsReceiptDetail } from "./goods-receipt-detail";

describe("GoodsReceiptDetail", () => {
  it("renders receipt, po, supplier, and line quantities", () => {
    const qc = new QueryClient();
    qc.setQueryData(["t1", "goods-receipt", "gr-1"], {
      id: "gr-1",
      grnNumber: "GRN-1",
      clientRef: "c1",
      projectId: "proj-1",
      purchaseOrderId: "po-1",
      purchaseOrderVersionId: "v1",
      supplierId: "sup-1",
      status: "Posted",
      receiptDate: "2026-12-18",
      deliveryNoteNo: null,
      vehicleRef: null,
      receivedBy: "u1",
      reversalReason: null,
      rowVersion: 1,
      lines: [
        {
          id: "l1",
          lineNo: 1,
          purchaseOrderLineId: "pol-1",
          purchaseOrderLineNo: 1,
          deliveredQty: 10,
          acceptedQty: 8,
          rejectedQty: 2,
          unitCode: "EA",
          originalUnitCode: null,
          condition: "Good",
          rejectionReason: "damaged",
          toleranceDecision: "accepted",
          batchRef: null,
          expiryDate: null,
          note: null,
        },
      ],
      attachments: [],
    });
    qc.setQueryData(["t1", "purchase-order", "po-1"], {
      data: { poNumber: "PO-1", supplierId: "sup-1" },
    });
    qc.setQueryData(["t1", "suppliers"], {
      data: [{ partyId: "sup-1", nameEn: "Supplier One", nameAr: null }],
    });
    const html = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="en" messages={enMessages}>
          <GoodsReceiptDetail id="gr-1" />
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );
    expect(html).toContain("GRN-1");
    expect(html).toContain("PO-1");
    expect(html).toContain("Supplier One");
    expect(html).toContain("10/8/2");
  });
});
