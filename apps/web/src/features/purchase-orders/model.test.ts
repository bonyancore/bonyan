import { describe, expect, it } from "vitest";
import type { PurchaseOrder, PurchaseOrderVersion } from "./api";
import {
  canAmend,
  canCancel,
  canIssue,
  canReplaceAmendment,
  canSubmit,
  committedTotal,
  currentVersion,
  etagFor,
  pendingVersion,
  statusCounts,
} from "./model";

const version = (overrides: Partial<PurchaseOrderVersion> = {}): PurchaseOrderVersion => ({
  id: "v1",
  versionNo: 1,
  status: "draft",
  orderDate: "2026-12-01",
  currency: "SAR",
  paymentTermsCode: null,
  creditDays: 0,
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
  approvedBy: null,
  approvedAt: null,
  lines: [],
  ...overrides,
});

const order = (overrides: Partial<PurchaseOrder> = {}): PurchaseOrder => ({
  id: "po-1",
  poNumber: "PO-1071",
  projectId: "proj-1",
  supplierId: "sup-1",
  origin: "manual",
  status: "draft",
  currentVersionNo: 1,
  pendingVersionNo: null,
  approvalInstanceId: null,
  issuedAt: null,
  issuedBy: null,
  cancelReason: null,
  rowVersion: 3,
  versions: [version()],
  ...overrides,
});

describe("purchase order model", () => {
  it("formats the ETag from the row version", () => {
    expect(etagFor(7)).toBe('"7"');
  });

  it("selects the current and pending versions", () => {
    const po = order({
      currentVersionNo: 1,
      pendingVersionNo: 2,
      versions: [version({ id: "v1", versionNo: 1 }), version({ id: "v2", versionNo: 2, status: "pending_approval" })],
    });
    expect(currentVersion(po)?.id).toBe("v1");
    expect(pendingVersion(po)?.id).toBe("v2");
    expect(pendingVersion(order())).toBeUndefined();
  });

  it("allows submit only from draft", () => {
    expect(canSubmit({ status: "draft" })).toBe(true);
    expect(canSubmit({ status: "pending_approval" })).toBe(false);
    expect(canSubmit({ status: "issued" })).toBe(false);
  });

  it("allows issue only when approved", () => {
    expect(canIssue({ status: "approved" })).toBe(true);
    expect(canIssue({ status: "draft" })).toBe(false);
    expect(canIssue({ status: "issued" })).toBe(false);
  });

  it("allows cancel until the order is cancelled or closed", () => {
    expect(canCancel({ status: "draft" })).toBe(true);
    expect(canCancel({ status: "pending_approval" })).toBe(true);
    expect(canCancel({ status: "approved" })).toBe(true);
    expect(canCancel({ status: "issued" })).toBe(true);
    expect(canCancel({ status: "cancelled" })).toBe(false);
    expect(canCancel({ status: "closed" })).toBe(false);
  });

  it("allows amending only issued orders without a pending version, and replacing draft amendments", () => {
    expect(canAmend({ status: "issued", pendingVersionNo: null })).toBe(true);
    expect(canAmend({ status: "issued", pendingVersionNo: 2 })).toBe(false);
    expect(canAmend({ status: "draft", pendingVersionNo: null })).toBe(false);

    const draftAmend = order({
      currentVersionNo: 1,
      pendingVersionNo: 2,
      versions: [version({ id: "v1", versionNo: 1 }), version({ id: "v2", versionNo: 2, status: "draft" })],
    });
    expect(canReplaceAmendment(draftAmend)).toBe(true);
    expect(canReplaceAmendment(order())).toBe(false);
  });

  it("counts every status, including zero", () => {
    const counts = statusCounts([
      order({ id: "a", status: "draft" }),
      order({ id: "b", status: "draft" }),
      order({ id: "c", status: "issued" }),
    ]);
    expect(counts.draft).toBe(2);
    expect(counts.issued).toBe(1);
    expect(counts.pending_approval).toBe(0);
    expect(counts.cancelled).toBe(0);
  });

  it("sums current-version totals and reports the currency", () => {
    const result = committedTotal([
      order({ id: "a", versions: [version({ totalAmount: 1000 })] }),
      order({ id: "b", versions: [version({ totalAmount: 2500 })] }),
    ]);
    expect(result).toEqual({ total: 3500, currency: "SAR" });
  });

  it("returns null committed total when no version is available", () => {
    expect(committedTotal([])).toBeNull();
    expect(committedTotal([order({ versions: [] })])).toBeNull();
  });
});
