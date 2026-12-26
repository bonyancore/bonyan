export const PAYMENT_BATCH_STATUSES = [
  "draft",
  "pending_approval",
  "approved",
  "released",
  "partly_executed",
  "executed",
  "cancelled",
] as const;

export type PaymentBatchStatus = (typeof PAYMENT_BATCH_STATUSES)[number];

export const PAYMENT_STATUSES = [
  "scheduled",
  "released",
  "executed",
  "failed",
  "cancelled",
  "reversed",
] as const;

export type PaymentStatus = (typeof PAYMENT_STATUSES)[number];
