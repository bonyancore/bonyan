export const GOODS_RECEIPT_STATUSES = [
  "draft",
  "posted",
  "cancelled",
  "reversed",
] as const;

export type GoodsReceiptStatus = (typeof GOODS_RECEIPT_STATUSES)[number];
