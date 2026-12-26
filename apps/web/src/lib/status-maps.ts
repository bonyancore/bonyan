import type { SemanticState } from "./status";

/**
 * Domain status → semantic state (plan UX-003).
 *
 * Feature modules must map their API status strings through this file before
 * they choose a colour. Unknown statuses fall back to `neutral`, never to a
 * misleading success/blocked state.
 */
const normalize = (status: string | null | undefined) =>
  (status ?? "").trim().toLowerCase().replace(/[\s-]+/g, "_");

function fromTable(table: Record<string, SemanticState>, status: string | null | undefined): SemanticState {
  return table[normalize(status)] ?? "neutral";
}

const PROJECT: Record<string, SemanticState> = {
  draft: "neutral",
  setup: "inProgress",
  active: "completed",
  on_hold: "attention",
  closing: "inProgress",
  closed: "neutral",
  cancelled: "cancelled",
};

const PURCHASE_ORDER: Record<string, SemanticState> = {
  draft: "neutral",
  pending_approval: "waiting",
  approved: "completed",
  issued: "inProgress",
  acknowledged: "inProgress",
  partly_received: "inProgress",
  received: "completed",
  closed: "completed",
  cancelled: "cancelled",
};

const PURCHASE_REQUEST: Record<string, SemanticState> = {
  draft: "neutral",
  submitted: "waiting",
  pending_approval: "waiting",
  approved: "completed",
  rejected: "rejected",
  converted: "completed",
  ordered: "completed",
  cancelled: "cancelled",
};

const RFQ: Record<string, SemanticState> = {
  draft: "neutral",
  sent: "inProgress",
  closed: "waiting",
  awarded: "completed",
  cancelled: "cancelled",
};

const SUPPLIER_INVOICE: Record<string, SemanticState> = {
  draft: "neutral",
  received: "inProgress",
  submitted: "waiting",
  pending_review: "waiting",
  matched: "completed",
  approved: "completed",
  disputed: "blocked",
  rejected: "rejected",
  paid: "completed",
  cancelled: "cancelled",
};

const PAYMENT_BATCH: Record<string, SemanticState> = {
  draft: "neutral",
  prepared: "inProgress",
  pending_approval: "waiting",
  approved: "inProgress",
  executed: "completed",
  failed: "blocked",
  reversed: "cancelled",
  cancelled: "cancelled",
};

const SITE_REQUEST: Record<string, SemanticState> = {
  draft: "neutral",
  submitted: "waiting",
  pending_approval: "waiting",
  approved: "completed",
  rejected: "rejected",
  confirmed: "completed",
  cancelled: "cancelled",
};

const PROGRESS_ENTRY: Record<string, SemanticState> = {
  draft: "neutral",
  submitted: "waiting",
  pending_verification: "waiting",
  verified: "completed",
  approved: "completed",
  rejected: "rejected",
  returned: "attention",
  cancelled: "cancelled",
};

const APPROVAL: Record<string, SemanticState> = {
  pending: "waiting",
  in_progress: "inProgress",
  approved: "completed",
  rejected: "rejected",
  returned: "attention",
  cancelled: "cancelled",
  expired: "attention",
};

const VARIATION: Record<string, SemanticState> = {
  draft: "neutral",
  submitted: "waiting",
  pending_approval: "waiting",
  approved: "completed",
  rejected: "rejected",
  withdrawn: "cancelled",
  cancelled: "cancelled",
};

const BASELINE: Record<string, SemanticState> = {
  draft: "neutral",
  pending_approval: "waiting",
  approved: "completed",
  cancelled: "cancelled",
};

const PAYMENT_APPLICATION: Record<string, SemanticState> = {
  draft: "neutral",
  pending_review: "waiting",
  returned: "attention",
  submitted: "waiting",
  certified: "completed",
  invoiced: "inProgress",
  partially_collected: "inProgress",
  collected: "completed",
  rejected: "rejected",
  cancelled: "cancelled",
};

const EXCEPTION: Record<string, SemanticState> = {
  open: "attention",
  acknowledged: "waiting",
  snoozed: "neutral",
  resolved: "completed",
  dismissed: "cancelled",
};

export const stateForProjectStatus = (s: string | null | undefined) => fromTable(PROJECT, s);
export const stateForPurchaseOrderStatus = (s: string | null | undefined) => fromTable(PURCHASE_ORDER, s);
export const stateForPurchaseRequestStatus = (s: string | null | undefined) => fromTable(PURCHASE_REQUEST, s);
export const stateForRfqStatus = (s: string | null | undefined) => fromTable(RFQ, s);
export const stateForSupplierInvoiceStatus = (s: string | null | undefined) => fromTable(SUPPLIER_INVOICE, s);
export const stateForPaymentBatchStatus = (s: string | null | undefined) => fromTable(PAYMENT_BATCH, s);
export const stateForSiteRequestStatus = (s: string | null | undefined) => fromTable(SITE_REQUEST, s);
export const stateForProgressEntryStatus = (s: string | null | undefined) => fromTable(PROGRESS_ENTRY, s);
export const stateForApprovalStatus = (s: string | null | undefined) => fromTable(APPROVAL, s);
export const stateForVariationStatus = (s: string | null | undefined) => fromTable(VARIATION, s);
export const stateForBaselineStatus = (s: string | null | undefined) => fromTable(BASELINE, s);
export const stateForPaymentApplicationStatus = (s: string | null | undefined) =>
  fromTable(PAYMENT_APPLICATION, s);
export const stateForExceptionState = (s: string | null | undefined) => fromTable(EXCEPTION, s);

/**
 * Audit/activity action → semantic state. Used by record histories; it keeps
 * destructive or blocked actions visually distinct from completed ones.
 */
export function stateForAuditAction(action: string | null | undefined): SemanticState {
  const value = normalize(action);
  if (!value) return "neutral";
  if (value.includes("reject") || value.includes("fail") || value.includes("block")) return "blocked";
  if (value.includes("cancel") || value.includes("reverse") || value.includes("delete")) return "cancelled";
  if (value.includes("return") || value.includes("snooze") || value.includes("warn")) return "attention";
  if (value.includes("approve") || value.includes("issue") || value.includes("post")) return "completed";
  if (value.includes("submit") || value.includes("send") || value.includes("request")) return "waiting";
  if (value.includes("create") || value.includes("receive") || value.includes("close")) return "completed";
  if (value.includes("update") || value.includes("edit") || value.includes("amend")) return "inProgress";
  return "neutral";
}
