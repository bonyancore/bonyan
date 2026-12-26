export const CURRENCY_PATTERN = /^[A-Z]{3}$/;

export const PURCHASE_REQUEST_PRIORITIES = ["normal", "urgent"] as const;
export type PurchaseRequestPriority = (typeof PURCHASE_REQUEST_PRIORITIES)[number];

export interface DraftLine {
  workPackageId: string;
  costCodeId: string;
  itemDescription: string;
  quantity: string;
  unitCode: string;
  neededByDate: string;
  estimatedUnitPrice: string;
}

export type DraftLineField = keyof DraftLine;
export type DraftLineErrorKey =
  | "validationWorkPackage"
  | "validationCostCode"
  | "validationItem"
  | "validationQuantity"
  | "validationUnit"
  | "validationNeededBy"
  | "validationPrice";

export function isPositiveQuantity(value: string): boolean {
  if (!value.trim()) return false;
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed > 0;
}

export function isOptionalNonNegativePrice(value: string): boolean {
  if (!value.trim()) return true;
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed >= 0;
}

export function isValidDateOnly(value: string): boolean {
  return /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value));
}

/** Client-side UX validation only. The backend remains authoritative. */
export function validateDraftLine(line: DraftLine): Partial<Record<DraftLineField, DraftLineErrorKey>> {
  const errors: Partial<Record<DraftLineField, DraftLineErrorKey>> = {};
  if (!line.workPackageId) errors.workPackageId = "validationWorkPackage";
  if (!line.costCodeId) errors.costCodeId = "validationCostCode";
  if (line.itemDescription.trim().length < 3) errors.itemDescription = "validationItem";
  if (!isPositiveQuantity(line.quantity)) errors.quantity = "validationQuantity";
  if (!line.unitCode) errors.unitCode = "validationUnit";
  if (!isValidDateOnly(line.neededByDate)) errors.neededByDate = "validationNeededBy";
  if (!isOptionalNonNegativePrice(line.estimatedUnitPrice)) {
    errors.estimatedUnitPrice = "validationPrice";
  }
  return errors;
}

/** Only a draft can be submitted; the backend enforces the same rule. */
export function canSubmitPurchaseRequest(status: string): boolean {
  return status.toLowerCase() === "draft";
}

export function canCancelPurchaseRequest(status: string): boolean {
  const normalized = status.toLowerCase();
  return normalized === "draft" || normalized === "submitted" || normalized === "approved";
}

export type PurchaseRequestStatusLabelKey =
  | "statusDraft"
  | "statusSubmitted"
  | "statusApproved"
  | "statusRejected"
  | "statusCancelled"
  | "statusPartlyOrdered"
  | "statusOrdered"
  | "statusPartlyDelivered"
  | "statusDelivered"
  | "statusClosed";

const STATUS_KEYS: Record<string, PurchaseRequestStatusLabelKey> = {
  draft: "statusDraft",
  submitted: "statusSubmitted",
  approved: "statusApproved",
  rejected: "statusRejected",
  cancelled: "statusCancelled",
  partly_ordered: "statusPartlyOrdered",
  ordered: "statusOrdered",
  partly_delivered: "statusPartlyDelivered",
  delivered: "statusDelivered",
  closed: "statusClosed",
};

export function purchaseRequestStatusLabelKey(status: string): PurchaseRequestStatusLabelKey {
  return STATUS_KEYS[status.toLowerCase()] ?? "statusDraft";
}

export function purchaseRequestLineTotal(line: {
  quantity: number;
  estimatedUnitPrice: number | null;
}): number | null {
  if (line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined) return null;
  return line.quantity * line.estimatedUnitPrice;
}

export function hasAnyUnpricedLine(lines: { estimatedUnitPrice: number | null }[]): boolean {
  return lines.some((line) => line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined);
}
