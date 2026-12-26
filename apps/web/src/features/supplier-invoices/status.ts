export const SUPPLIER_INVOICE_STATUSES = [
  "draft",
  "matched",
  "requires_review",
  "disputed",
  "pending_approval",
  "approved",
  "posted",
  "on_hold",
  "rejected",
  "cancelled",
  "reversed",
] as const;

export type SupplierInvoiceStatus = (typeof SUPPLIER_INVOICE_STATUSES)[number];
