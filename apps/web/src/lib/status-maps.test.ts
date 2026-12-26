import { describe, expect, it } from "vitest";
import {
  stateForApprovalStatus,
  stateForAuditAction,
  stateForPaymentApplicationStatus,
  stateForPaymentBatchStatus,
  stateForProgressEntryStatus,
  stateForProjectStatus,
  stateForPurchaseOrderStatus,
  stateForPurchaseRequestStatus,
  stateForRfqStatus,
  stateForSupplierInvoiceStatus,
  stateForVariationStatus,
} from "./status-maps";

describe("domain status maps", () => {
  it("maps purchase-order lifecycle statuses to semantic states", () => {
    expect(stateForPurchaseOrderStatus("pending_approval")).toBe("waiting");
    expect(stateForPurchaseOrderStatus("issued")).toBe("inProgress");
    expect(stateForPurchaseOrderStatus("closed")).toBe("completed");
    expect(stateForPurchaseOrderStatus("cancelled")).toBe("cancelled");
  });

  it("keeps draft distinct from pending approval", () => {
    expect(stateForPurchaseRequestStatus("draft")).toBe("neutral");
    expect(stateForPurchaseRequestStatus("pending_approval")).toBe("waiting");
    expect(stateForPurchaseRequestStatus("approved")).toBe("completed");
  });

  it("does not treat rejected records as completed", () => {
    expect(stateForSupplierInvoiceStatus("rejected")).toBe("rejected");
    expect(stateForSupplierInvoiceStatus("disputed")).toBe("blocked");
    expect(stateForVariationStatus("rejected")).toBe("rejected");
  });

  it("maps payment and approval states", () => {
    expect(stateForPaymentBatchStatus("failed")).toBe("blocked");
    expect(stateForPaymentBatchStatus("executed")).toBe("completed");
    expect(stateForApprovalStatus("pending")).toBe("waiting");
    expect(stateForApprovalStatus("returned")).toBe("attention");
  });

  it("keeps verified progress distinct from submitted progress", () => {
    expect(stateForProgressEntryStatus("submitted")).toBe("waiting");
    expect(stateForProgressEntryStatus("verified")).toBe("completed");
    expect(stateForProgressEntryStatus("returned")).toBe("attention");
  });

  it("maps RFQ, project, and payment-application states", () => {
    expect(stateForRfqStatus("awarded")).toBe("completed");
    expect(stateForRfqStatus("sent")).toBe("inProgress");
    expect(stateForProjectStatus("ACTIVE")).toBe("completed");
    expect(stateForProjectStatus("ON_HOLD")).toBe("attention");
    expect(stateForPaymentApplicationStatus("certified")).toBe("completed");
    expect(stateForPaymentApplicationStatus("pending_review")).toBe("waiting");
  });

  it("falls back to neutral for unknown statuses", () => {
    expect(stateForPurchaseOrderStatus("something_new")).toBe("neutral");
    expect(stateForPurchaseOrderStatus(null)).toBe("neutral");
  });
});

describe("audit action mapping", () => {
  it("distinguishes completed, waiting, blocked and cancelled actions", () => {
    expect(stateForAuditAction("approved")).toBe("completed");
    expect(stateForAuditAction("submitted")).toBe("waiting");
    expect(stateForAuditAction("rejected")).toBe("blocked");
    expect(stateForAuditAction("cancelled")).toBe("cancelled");
    expect(stateForAuditAction("updated")).toBe("inProgress");
    expect(stateForAuditAction("unknown_action")).toBe("neutral");
  });
});
