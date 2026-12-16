import type { ChipProps } from "@/components/ui/chip";

export type ChipTone = NonNullable<ChipProps["tone"]>;

/** Purchase-order statuses in lifecycle order, as the backend serialises them. */
export const PO_STATUSES = [
  "draft",
  "pending_approval",
  "approved",
  "issued",
  "cancelled",
  "closed",
] as const;

export type PoStatus = (typeof PO_STATUSES)[number];

const PO_STATUS_TONES: Record<string, ChipTone> = {
  draft: "neutral",
  pending_approval: "info",
  approved: "ok",
  issued: "ok",
  cancelled: "neutral",
  closed: "neutral",
};

const BUDGET_TONES: Record<string, ChipTone> = {
  not_checked: "neutral",
  within_budget: "ok",
  warning: "warn",
  hard_block: "danger",
};

export function poStatusTone(status: string): ChipTone {
  return PO_STATUS_TONES[status] ?? "neutral";
}

export function budgetDecisionTone(decision: string): ChipTone {
  return BUDGET_TONES[decision] ?? "neutral";
}

/** Literal key unions for i18n. */
export type PoStatusLabelKey =
  | "poStatusDraft"
  | "poStatusPendingApproval"
  | "poStatusApproved"
  | "poStatusIssued"
  | "poStatusCancelled"
  | "poStatusClosed";

export type BudgetDecisionLabelKey =
  | "budgetNotChecked"
  | "budgetWithin"
  | "budgetWarning"
  | "budgetHardBlock";

const PO_STATUS_KEYS: Record<string, PoStatusLabelKey> = {
  draft: "poStatusDraft",
  pending_approval: "poStatusPendingApproval",
  approved: "poStatusApproved",
  issued: "poStatusIssued",
  cancelled: "poStatusCancelled",
  closed: "poStatusClosed",
};

const BUDGET_KEYS: Record<string, BudgetDecisionLabelKey> = {
  not_checked: "budgetNotChecked",
  within_budget: "budgetWithin",
  warning: "budgetWarning",
  hard_block: "budgetHardBlock",
};

export function poStatusLabelKey(status: string): PoStatusLabelKey {
  return PO_STATUS_KEYS[status] ?? "poStatusDraft";
}

export function budgetDecisionLabelKey(decision: string): BudgetDecisionLabelKey {
  return BUDGET_KEYS[decision] ?? "budgetNotChecked";
}

export type PoOriginLabelKey =
  | "poOriginManual"
  | "poOriginPurchaseRequest"
  | "poOriginRfqAward";

export function poOriginLabelKey(origin: string): PoOriginLabelKey {
  return origin === "purchase_request"
    ? "poOriginPurchaseRequest"
    : origin === "rfq_award"
      ? "poOriginRfqAward"
      : "poOriginManual";
}
