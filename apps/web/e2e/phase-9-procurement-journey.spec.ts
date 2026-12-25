import { expect, test } from "@playwright/test";
import {
  PROJECT,
  PROJECT_ID,
  asRecord,
  delay,
  installActiveProject,
  json,
  makeUser,
  maybeConfirm,
  mockApi,
  mockSession,
  problem,
  signIn,
} from "./phase-9-helpers";

/**
 * Phase 9 — Procurement end-to-end journey.
 * Purchase request -> RFQ -> purchase order -> goods receipt -> supplier
 * invoice -> payment batch, plus rejection/conflict/network/permission variants.
 */

const PROCUREMENT_PERMISSIONS = [
  "core.project.view",
  "core.work_package.view",
  "core.cost_code.view",
  "core.zone.view",
  "procurement.purchase_request.view",
  "procurement.purchase_request.create",
  "procurement.rfq.view",
  "procurement.rfq.create",
  "procurement.rfq.invite",
  "procurement.rfq.quote.capture",
  "procurement.rfq.close",
  "procurement.rfq.award",
  "procurement.rfq.cancel",
  "procurement.purchase_order.view",
  "procurement.purchase_order.create",
  "procurement.purchase_order.issue",
  "procurement.purchase_order.amend",
  "procurement.purchase_order.cancel",
  "procurement.goods_receipt.view",
  "procurement.goods_receipt.create",
  "procurement.goods_receipt.post",
  "procurement.goods_receipt.edit",
  "procurement.goods_receipt.reverse",
  "procurement.supplier_invoice.view",
  "procurement.supplier_invoice.match",
  "procurement.supplier_invoice.create",
  "procurement.supplier_invoice.dispute",
  "procurement.supplier_invoice.approve",
  "procurement.supplier_invoice.post",
  "procurement.supplier_invoice.hold",
  "procurement.supplier_invoice.reject",
  "procurement.payment_batch.view",
  "procurement.payment_batch.create",
  "procurement.payment_batch.release",
  "procurement.payment_batch.execute",
  "procurement.payment_batch.cancel",
  "procurement.supplier.view",
  "procurement.price.view",
  "platform.notification.view",
];

const READ_ONLY_PERMISSIONS = [
  "core.project.view",
  "procurement.purchase_request.view",
  "procurement.purchase_order.view",
  "procurement.goods_receipt.view",
  "procurement.supplier_invoice.view",
  "procurement.supplier_invoice.match",
  "procurement.payment_batch.view",
  "platform.notification.view",
];

function makePo(status: string) {
  return {
    id: "po-1",
    poNumber: "PO-2026-001",
    projectId: PROJECT_ID,
    supplierId: "sup-1",
    origin: "rfq",
    status,
    currentVersionNo: 1,
    pendingVersionNo: null,
    approvalInstanceId: "appr-1",
    issuedAt: status === "issued" ? "2026-12-12T10:00:00Z" : null,
    issuedBy: status === "issued" ? "u-pm" : null,
    cancelReason: null,
    rowVersion: 1,
    sourcePurchaseRequestId: "pr-1",
    sourceRfqId: "rfq-1",
    versions: [
      {
        id: "po-v1",
        versionNo: 1,
        status: status === "issued" ? "issued" : "approved",
        orderDate: "2026-12-10",
        currency: "SAR",
        paymentTermsCode: "net30",
        creditDays: 30,
        fxRate: 1,
        headerDiscountAmount: 0,
        transportAmount: 0,
        transportVatRatePct: 0,
        subtotalAmount: 45000,
        vatAmount: 0,
        totalAmount: 45000,
        baseTotalAmount: 45000,
        otherChargesAmount: 0,
        budgetDecision: "within_budget",
        changeReason: null,
        approvedBy: "u-pm",
        approvedAt: "2026-12-11T10:00:00Z",
        lines: [
          {
            id: "po-line-1",
            lineNo: 1,
            purchaseRequestLineId: "pr-line-1",
            quoteLineId: "q-line-1",
            materialId: null,
            description: "Rebar 16mm",
            quantity: 10,
            unitCode: "TON",
            unitPrice: 4500,
            discountPct: 0,
            vatRatePct: 0,
            lineAmount: 45000,
            lineVatAmount: 0,
            workPackageId: "wp-1",
            costCodeId: "cc-1",
            neededByDate: "2026-12-25",
            receiptRequired: true,
            leadTimeDays: 0,
            schedule: [],
          },
        ],
      },
    ],
  };
}

function createWorld(options: { permissions?: string[]; initialPoStatus?: string } = {}) {
  const user = makeUser(options.permissions ?? PROCUREMENT_PERMISSIONS);
  const flags = {
    rematch403: false,
    rematchNetwork: false,
    poConflict: false,
  };
  const state: Record<string, Record<string, unknown>> = {
    pr: {
      id: "pr-1",
      prNumber: "PR-2026-001",
      projectId: PROJECT_ID,
      siteRequestId: null,
      status: "draft",
      requestedBy: "u-pm",
      priority: "normal",
      notes: "Structural steel for block B",
      currency: "SAR",
      estimatedAmount: 45000,
      approvalInstanceId: null,
      budgetStatus: "within_budget",
      rejectionReason: null,
      rowVersion: 1,
      lines: [
        {
          id: "pr-line-1",
          workPackageId: "wp-1",
          costCodeId: "cc-1",
          materialId: null,
          itemDescription: "Rebar 16mm",
          quantity: 10,
          unitCode: "TON",
          neededByDate: "2026-12-25",
          estimatedUnitPrice: 4500,
          zoneId: null,
        },
      ],
      attachments: [],
      activity: [],
    },
    invoice: {
      status: "RequiresReview",
      disputeReason: null as string | null,
      holdReason: null as string | null,
    },
    batch: {
      status: "Draft",
      submittedAt: null as string | null,
      approvedAt: null as string | null,
      releasedAt: null as string | null,
    },
    gr: { status: "Draft" },
    po: { status: options.initialPoStatus ?? "approved" },
    payment: {
      status: "Released",
      executedDate: null as string | null,
      bankReference: null as string | null,
    },
  };
  const calls = {
    prSubmit: 0,
    poIssue: 0,
    grPost: 0,
    rematch: 0,
    batchSubmit: 0,
    batchRelease: 0,
    execute: 0,
    executedWithBankRef: "",
  };

  const prSummary = () => ({
    id: "pr-1",
    prNumber: "PR-2026-001",
    projectId: PROJECT_ID,
    status: state.pr.status,
    priority: "normal",
    currency: "SAR",
    estimatedAmount: 45000,
    approvalInstanceId: null,
    rowVersion: state.pr.rowVersion,
    requestedBy: "u-pm",
    siteRequestId: null,
    neededByDate: "2026-12-25",
    workPackageId: "wp-1",
    costCodeId: "cc-1",
  });

  const rfq = {
    id: "rfq-1",
    rfqNumber: "RFQ-2026-001",
    projectId: PROJECT_ID,
    title: "Structural Steel",
    status: "awarded",
    deadlineAt: "2026-12-20T12:00:00Z",
    needByDate: "2026-12-25",
    instructions: null,
    sentAt: "2026-12-16T10:00:00Z",
    closedAt: "2026-12-16T12:00:00Z",
    awardedAt: "2026-12-16T14:00:00Z",
    awardedBy: "u-pm",
    awardReason: "Best score",
    awardOverrideReason: null,
    rowVersion: 3,
    sourcePurchaseRequestId: "pr-1",
    purchaseOrderId: "po-1",
    lines: [
      {
        id: "rfq-line-1",
        purchaseRequestLineId: "pr-line-1",
        workPackageId: "wp-1",
        costCodeId: "cc-1",
        materialId: null,
        description: "Rebar 16mm",
        quantity: 10,
        unitCode: "TON",
      },
    ],
    invitations: [],
    quotes: [],
    comparison: [],
  };

  const poSummary = () => ({
    id: "po-1",
    poNumber: "PO-2026-001",
    projectId: PROJECT_ID,
    supplierId: "sup-1",
    origin: "rfq",
    status: state.po.status,
    currency: "SAR",
    totalAmount: 45000,
    currentVersionNo: 1,
    rowVersion: 1,
  });

  const grSummary = () => ({
    id: "gr-1",
    grnNumber: "GRN-2026-001",
    projectId: PROJECT_ID,
    purchaseOrderId: "po-1",
    supplierId: "sup-1",
    status: state.gr.status,
    receiptDate: "2026-12-18",
    acceptedCount: 1,
  });

  const grDetail = () => ({
    id: "gr-1",
    grnNumber: "GRN-2026-001",
    clientRef: "GR-REF-1",
    projectId: PROJECT_ID,
    purchaseOrderId: "po-1",
    purchaseOrderVersionId: "po-v1",
    supplierId: "sup-1",
    status: state.gr.status,
    receiptDate: "2026-12-18",
    deliveryNoteNo: "DN-77",
    vehicleRef: null,
    receivedBy: "u-pm",
    reversalReason: null,
    rowVersion: 1,
    lines: [
      {
        id: "gr-line-1",
        lineNo: 1,
        purchaseOrderLineId: "po-line-1",
        purchaseOrderLineNo: 1,
        deliveredQty: 10,
        acceptedQty: 8,
        rejectedQty: 2,
        unitCode: "TON",
        originalUnitCode: null,
        condition: "partial",
        rejectionReason: "Damaged bars",
        toleranceDecision: "partial_accept",
        batchRef: null,
        expiryDate: null,
        note: null,
      },
    ],
    attachments: [
      { id: "att-1", fileId: "file-1", goodsReceiptLineId: "gr-line-1", kind: "photo", takenAt: "2026-12-18" },
    ],
  });

  const invoiceSummary = () => ({
    id: "inv-1",
    invoiceNumber: "INV-2026-001",
    supplierInvoiceNumber: "SUP-INV-77",
    projectId: PROJECT_ID,
    supplierId: "sup-1",
    purchaseOrderId: "po-1",
    invoiceDate: "2026-12-19",
    currency: "SAR",
    totalAmount: 45000,
    amountPaid: 0,
    status: state.invoice.status,
  });

  const invoiceDetail = () => ({
    id: "inv-1",
    invoiceNumber: "INV-2026-001",
    supplierInvoiceNumber: "SUP-INV-77",
    projectId: PROJECT_ID,
    supplierId: "sup-1",
    purchaseOrderId: "po-1",
    purchaseOrderVersionId: "po-v1",
    invoiceDate: "2026-12-19",
    dueDate: "2027-01-18",
    currency: "SAR",
    subtotalAmount: 45000,
    taxAmount: 0,
    printedGrossAmount: 45000,
    deductionAmount: 0,
    totalAmount: 45000,
    amountPaid: 0,
    status: state.invoice.status,
    disputeReason: state.invoice.disputeReason,
    holdReason: state.invoice.holdReason,
    approvalInstanceId: null,
    rowVersion: 1,
    lines: [
      {
        id: "inv-line-1",
        lineNo: 1,
        purchaseOrderLineId: "po-line-1",
        purchaseOrderLineNo: 1,
        description: "Rebar 16mm",
        quantity: 10,
        unitCode: "TON",
        unitPrice: 4500,
        originalUnitCode: null,
        conversionFactor: 1,
        taxRatePct: 0,
        lineAmount: 45000,
        taxAmount: 0,
        matchResult: "price_variance",
        matchableQuantity: 8,
        quantityVariance: 2,
        priceVariancePct: 5,
        amountVariance: 2250,
        accruedAmountMatched: 36000,
      },
    ],
  });

  const batchSummary = () => ({
    id: "pb-1",
    batchNumber: "PB-2026-001",
    projectId: PROJECT_ID,
    currency: "SAR",
    status: state.batch.status,
    totalAmount: 5000,
    approvalInstanceId: null,
    submittedAt: state.batch.submittedAt,
    approvedAt: state.batch.approvedAt,
    releasedAt: state.batch.releasedAt,
    cancelReason: null,
  });

  const batchDetail = () => ({
    id: "pb-1",
    batchNumber: "PB-2026-001",
    projectId: PROJECT_ID,
    currency: "SAR",
    status: state.batch.status,
    totalAmount: 5000,
    approvalInstanceId: null,
    submittedAt: "2026-12-19T09:00:00Z",
    approvedAt: "2026-12-19T10:00:00Z",
    releasedAt: "2026-12-19T11:00:00Z",
    cancelReason: null,
    rowVersion: 1,
    payments: [
      {
        id: "pay-1",
        paymentNumber: "PAY-2026-001",
        supplierId: "sup-1",
        projectId: PROJECT_ID,
        amount: 5000,
        currency: "SAR",
        status: state.payment.status,
        scheduledDate: "2026-12-22",
        method: "bank_transfer",
        bankReference: state.payment.bankReference,
        executedDate: state.payment.executedDate,
        failureReason: null,
        allocations: [
          {
            invoiceId: "inv-1",
            purchaseOrderId: "po-1",
            cashAmount: 5000,
            paidExVatAmount: 5000,
            settledFraction: 1,
            workPackageId: "wp-1",
          },
        ],
      },
    ],
  });

  const handler = async ({ route, path, method, body }: Parameters<NonNullable<Parameters<typeof mockApi>[1]["handler"]>>[0]) => {
    const full = path;
    const payload = asRecord(body);

    // Purchase requests
    if (full === "/api/v1/procurement/purchase-requests/pr-1/submit" && method === "POST") {
      calls.prSubmit += 1;
      await delay(500);
      state.pr = { ...state.pr, status: "submitted", rowVersion: Number(state.pr.rowVersion) + 1 };
      await json(route, state.pr);
      return true;
    }
    if (full === "/api/v1/procurement/purchase-requests/pr-1" && method === "GET") {
      await json(route, state.pr);
      return true;
    }
    if (full === "/api/v1/procurement/purchase-requests" && method === "GET") {
      await json(route, { items: [prSummary()], page: 1, pageSize: 50, totalCount: 1 });
      return true;
    }

    // RFQs
    if (full === "/api/v1/procurement/rfqs/rfq-1" && method === "GET") {
      await json(route, rfq);
      return true;
    }
    if (full === "/api/v1/procurement/rfqs" && method === "GET") {
      await json(route, { items: [rfq], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }

    // Purchase orders
    if (full === "/api/v1/procurement/purchase-orders/po-1/submit" && method === "POST") {
      if (flags.poConflict) {
        await problem(route, 412, "Precondition failed");
        return true;
      }
      state.po = { ...state.po, status: "pending_approval" };
      await json(route, makePo(String(state.po.status)));
      return true;
    }
    if (full === "/api/v1/procurement/purchase-orders/po-1/issue" && method === "POST") {
      if (flags.poConflict) {
        await problem(route, 412, "Precondition failed");
        return true;
      }
      calls.poIssue += 1;
      state.po = { ...state.po, status: "issued" };
      await json(route, makePo("issued"));
      return true;
    }
    if (full === "/api/v1/procurement/purchase-orders/po-1" && method === "GET") {
      await json(route, makePo(String(state.po.status)), 200, { ETag: '"1"' });
      return true;
    }
    if (full === "/api/v1/procurement/purchase-orders" && method === "GET") {
      await json(route, { items: [poSummary()], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }

    // Goods receipts
    if (full === "/api/v1/procurement/goods-receipts/gr-1/post" && method === "POST") {
      calls.grPost += 1;
      state.gr = { ...state.gr, status: "Posted" };
      await json(route, grSummary());
      return true;
    }
    if (full === "/api/v1/procurement/goods-receipts/gr-1" && method === "GET") {
      await json(route, grDetail());
      return true;
    }
    if (full === "/api/v1/procurement/goods-receipts" && method === "GET") {
      await json(route, { items: [grSummary()], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }

    // Supplier invoices
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/rematch" && method === "POST") {
      calls.rematch += 1;
      if (flags.rematch403) {
        await problem(route, 403, "Forbidden");
        return true;
      }
      if (flags.rematchNetwork) {
        await route.abort("failed");
        return true;
      }
      state.invoice = { ...state.invoice, status: "Matched" };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/hold" && method === "POST") {
      state.invoice = {
        ...state.invoice,
        status: "OnHold",
        holdReason: String(payload.reason ?? "Held"),
      };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/release-hold" && method === "POST") {
      state.invoice = { ...state.invoice, status: "Matched", holdReason: null };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/disputes" && method === "POST") {
      state.invoice = {
        ...state.invoice,
        status: "Disputed",
        disputeReason: String(payload.reason ?? "Disputed"),
      };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/approve-for-payment" && method === "POST") {
      state.invoice = { ...state.invoice, status: "Approved" };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1/post" && method === "POST") {
      state.invoice = { ...state.invoice, status: "Posted" };
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices/inv-1" && method === "GET") {
      await json(route, invoiceDetail());
      return true;
    }
    if (full === "/api/v1/procurement/supplier-invoices" && method === "GET") {
      await json(route, { items: [invoiceSummary()], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }

    // Payment batches
    if (full === "/api/v1/procurement/payment-batches/pb-1/submit" && method === "POST") {
      calls.batchSubmit += 1;
      state.batch = {
        ...state.batch,
        status: "Approved",
        submittedAt: "2026-12-19T09:00:00Z",
        approvedAt: "2026-12-19T10:00:00Z",
      };
      await json(route, batchSummary());
      return true;
    }
    if (full === "/api/v1/procurement/payment-batches/pb-1/release" && method === "POST") {
      calls.batchRelease += 1;
      state.batch = { ...state.batch, status: "Released", releasedAt: "2026-12-19T11:00:00Z" };
      await json(route, batchSummary());
      return true;
    }
    if (full === "/api/v1/procurement/payment-batches/pb-1/payments/pay-1/execute" && method === "POST") {
      calls.execute += 1;
      calls.executedWithBankRef = String(payload.bankReference ?? "");
      state.payment = {
        ...state.payment,
        status: "Executed",
        executedDate: String(payload.executedDate ?? "2026-12-22"),
        bankReference: String(payload.bankReference ?? ""),
      };
      state.batch = { ...state.batch, status: "Executed" };
      await json(route, batchDetail());
      return true;
    }
    if (full === "/api/v1/procurement/payment-batches/pb-1" && method === "GET") {
      await json(route, batchDetail());
      return true;
    }
    if (full === "/api/v1/procurement/payment-batches" && method === "GET") {
      await json(route, { items: [batchSummary()], page: 1, pageSize: 100, totalCount: 1 });
      return true;
    }

    // Shared lookups
    if (full === "/api/v1/procurement/suppliers" && method === "GET") {
      await json(route, [
        {
          partyId: "sup-1",
          partyNo: "SUP-001",
          nameAr: "مورد الصلب",
          nameEn: "Steel Supplier LLC",
          partyStatus: "active",
          status: "active",
        },
      ]);
      return true;
    }
    if (full === `/api/v1/core/projects/${PROJECT_ID}` && method === "GET") {
      await json(route, PROJECT);
      return true;
    }
    if (full.endsWith("/work-packages") && method === "GET") {
      await json(route, { items: [] });
      return true;
    }
    if ((full.endsWith("/zones") || full.includes("/cost-codes")) && method === "GET") {
      await json(route, []);
      return true;
    }
    return false;
  };

  return { user, flags, state, calls, handler };
}

test.describe("Phase 9 — Procurement journey", () => {
  test("runs PR → RFQ → PO → GR → invoice → payment with variants", async ({ page }) => {
    test.setTimeout(120_000);
    const world = createWorld();
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    // Purchase request detail + duplicate submit guard
    await page.goto("/en/procurement/purchase-requests/pr-1");
    await expect(page.getByText("PR-2026-001").first()).toBeVisible();
    await expect(page.getByText("Rebar 16mm").first()).toBeVisible();
    const submitPr = page.getByRole("button", { name: "Submit for approval", exact: true });
    await expect(submitPr).toBeVisible();
    await submitPr.click();
    await expect(page.getByRole("button", { name: "Submitting…", exact: true })).toBeDisabled();
    expect(world.calls.prSubmit).toBe(1);
    await expect(page.getByRole("button", { name: "Submit for approval", exact: true })).toBeHidden();

    // RFQ awarded → linked purchase order
    await page.goto("/en/procurement/rfqs/rfq-1");
    await expect(page.getByText("RFQ-2026-001").first()).toBeVisible();
    await expect(page.getByText("Award rationale")).toBeVisible();
    await expect(page.getByText("Best score").first()).toBeVisible();
    const poLink = page.locator('a[href*="/procurement/purchase-orders/po-1"]').first();
    await expect(poLink).toBeVisible();
    await poLink.click();
    await expect(page).toHaveURL(/\/en\/procurement\/purchase-orders\/po-1/);

    // Purchase order detail → issue
    await expect(page.getByText("PO-2026-001").first()).toBeVisible();
    await expect(page.getByRole("cell", { name: "Rebar 16mm" })).toBeVisible();
    await expect(page.locator('a[href*="/procurement/purchase-requests/pr-1"]').first()).toBeVisible();
    const issueButton = page.getByRole("button", { name: "Issue", exact: true });
    await expect(issueButton).toBeVisible();
    await issueButton.click();
    const issueDialog = page.getByRole("dialog");
    await expect(issueDialog).toBeVisible();
    await issueDialog.getByRole("button", { name: "Issue", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    expect(world.calls.poIssue).toBe(1);
    await expect(page.getByRole("button", { name: "Issue", exact: true })).toBeHidden();

    // Goods receipt list → post
    await page.goto("/en/procurement/goods-receipts");
    await expect(page.getByRole("link", { name: "GRN-2026-001", exact: true })).toBeVisible();
    await expect(page.getByText("Draft · 2026-12-18")).toBeVisible();
    await page.getByRole("button", { name: "Post", exact: true }).click();
    await maybeConfirm(page, "Post");
    expect(world.calls.grPost).toBe(1);
    await expect(page.getByText("Posted · 2026-12-18")).toBeVisible();
    await expect(page.getByRole("button", { name: "Reverse", exact: true })).toBeVisible();

    // Goods receipt detail: partial acceptance (delivered/accepted/rejected) and remaining
    await page.goto("/en/procurement/goods-receipts/gr-1");
    await expect(page.getByText("GRN-2026-001").first()).toBeVisible();
    await expect(page.getByText("10/8/2").first()).toBeVisible();
    await expect(page.getByText(/Remaining PO quantity: 2/)).toBeVisible();
    await expect(page.getByText(/Tolerance decision: partial_accept/)).toBeVisible();
    await expect(page.getByText(/Damaged bars/)).toBeVisible();
    await expect(page.getByText(/^photo/)).toBeVisible();

    // Supplier invoice list: hold → release hold → dispute → rematch → approve → post
    await page.goto("/en/procurement/supplier-invoices");
    await expect(page.getByText("SUP-INV-77").first()).toBeVisible();
    await expect(page.getByText("RequiresReview · SAR 45000")).toBeVisible();

    await page.getByRole("button", { name: "Hold", exact: true }).click();
    let dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.locator("input").first().fill("Price variance pending supplier confirmation");
    await dialog.getByRole("button", { name: "Hold", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    await expect(page.getByText("OnHold · SAR 45000")).toBeVisible();
    await expect(page.getByRole("button", { name: "Release hold", exact: true })).toBeVisible();

    await page.getByRole("button", { name: "Release hold", exact: true }).click();
    await expect(page.getByText("OnHold · SAR 45000")).toBeHidden();
    await expect(page.getByRole("button", { name: "Dispute", exact: true })).toBeVisible();

    await page.getByRole("button", { name: "Dispute", exact: true }).click();
    dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.locator("input").first().fill("Quantity rejected at gate");
    await dialog.getByRole("button", { name: "Dispute", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    await expect(page.getByText("Disputed · SAR 45000")).toBeVisible();

    world.flags.rematchNetwork = true;
    await page.getByRole("button", { name: "Rematch", exact: true }).click();
    await expect(
      page.getByText("Unable to reach the server. Check your connection and try again."),
    ).toBeVisible();
    world.flags.rematchNetwork = false;
    await page.getByRole("button", { name: "Rematch", exact: true }).click();
    await expect(page.getByText("Disputed · SAR 45000")).toBeHidden();
    await expect(page.getByRole("button", { name: "Approve for payment", exact: true })).toBeVisible();
    expect(world.calls.rematch).toBe(2);

    await page.getByRole("button", { name: "Approve for payment", exact: true }).click();
    await expect(page.getByRole("button", { name: "Post", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Post", exact: true }).click();
    await expect(page.getByText("Posted · SAR 45000")).toBeVisible();
    await expect(page.getByRole("button", { name: "Hold", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Rematch", exact: true })).toBeHidden();

    // Invoice detail: price + quantity variance, linked GR and payment batch
    await page.goto("/en/procurement/supplier-invoices/inv-1");
    await expect(page.getByText("SUP-INV-77").first()).toBeVisible();
    await expect(page.getByText("price_variance").first()).toBeVisible();
    await expect(page.getByText(/Qty variance: 2 · Matchable qty: 8/)).toBeVisible();
    await expect(page.getByText("GRN-2026-001").first()).toBeVisible();
    await expect(page.getByText("PB-2026-001").first()).toBeVisible();

    // Payment batch list: submit → release
    await page.goto("/en/procurement/payment-batches");
    await expect(page.getByRole("link", { name: "PB-2026-001", exact: true })).toBeVisible();
    await expect(page.getByText("Draft · SAR 5000")).toBeVisible();
    await page.getByRole("button", { name: "Submit", exact: true }).click();
    await maybeConfirm(page, "Submit");
    expect(world.calls.batchSubmit).toBe(1);
    await expect(page.getByText("Approved · SAR 5000")).toBeVisible();
    await expect(page.getByRole("button", { name: "Release", exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Release", exact: true }).click();
    await maybeConfirm(page, "Release");
    expect(world.calls.batchRelease).toBe(1);
    await expect(page.getByText("Released · SAR 5000")).toBeVisible();
    await expect(page.getByRole("button", { name: "Release", exact: true })).toBeHidden();

    // Payment batch detail: execute payment with bank reference
    await page.goto("/en/procurement/payment-batches/pb-1");
    await expect(page.getByText("PB-2026-001").first()).toBeVisible();
    await page.getByRole("button", { name: "Execute", exact: true }).click();
    dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.locator('input[type="date"]').fill("2026-12-22");
    await dialog.locator('input:not([type="date"])').first().fill("BNK-9001");
    await dialog.getByRole("button", { name: "Execute", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    expect(world.calls.execute).toBe(1);
    expect(world.calls.executedWithBankRef).toBe("BNK-9001");
    await expect(page.getByText(/Bank reference: BNK-9001/)).toBeVisible();
    await expect(page.getByText(/Executed/).first()).toBeVisible();
  });

  test("reports stale-version conflict on purchase order issue", async ({ page }) => {
    const world = createWorld();
    world.flags.poConflict = true;
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    await page.goto("/en/procurement/purchase-orders/po-1");
    await expect(page.getByText("PO-2026-001").first()).toBeVisible();
    await page.getByRole("button", { name: "Issue", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.getByRole("button", { name: "Issue", exact: true }).click();
    await expect(dialog).toBeVisible();
    await dialog.getByRole("button", { name: "Cancel", exact: true }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    await expect(
      page.getByText("This record was updated elsewhere. Refresh and review the latest state."),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Issue", exact: true })).toBeVisible();
  });

  test("hides unauthorized actions and reports 403 on a mutation", async ({ page }) => {
    const world = createWorld({ permissions: READ_ONLY_PERMISSIONS });
    world.flags.rematch403 = true;
    await mockSession(page, { user: world.user });
    await mockApi(page, { user: world.user, projects: [PROJECT], handler: world.handler });
    await installActiveProject(page, PROJECT_ID);
    await signIn(page, world.user.email);

    await page.goto("/en/procurement/purchase-requests/pr-1");
    await expect(page.getByText("PR-2026-001").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Submit for approval", exact: true })).toBeHidden();

    await page.goto("/en/procurement/purchase-orders/po-1");
    await expect(page.getByText("PO-2026-001").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Issue", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Submit", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Cancel order", exact: true })).toBeHidden();

    await page.goto("/en/procurement/supplier-invoices");
    await expect(page.getByText("SUP-INV-77").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Rematch", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Hold", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Release hold", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Dispute", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Approve for payment", exact: true })).toBeHidden();
    await expect(page.getByRole("button", { name: "Post", exact: true })).toBeHidden();

    await page.getByRole("button", { name: "Rematch", exact: true }).click();
    await expect(
      page.getByText("You do not have permission to perform this action."),
    ).toBeVisible();
    expect(world.calls.rematch).toBe(1);

    await page.goto("/en/procurement/payment-batches/pb-1");
    await expect(page.getByText("PB-2026-001").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Execute", exact: true })).toBeHidden();
  });
});
