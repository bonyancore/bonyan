import type { ChipProps } from "@/components/ui/chip";
import {
  purchaseRequestStatusLabelKey,
  type PurchaseRequestStatusLabelKey,
} from "./model";

type ChipTone = NonNullable<ChipProps["tone"]>;

const STATUS_TONES: Record<string, ChipTone> = {
  draft: "neutral",
  submitted: "info",
  approved: "ok",
  rejected: "danger",
  cancelled: "neutral",
  partly_ordered: "info",
  ordered: "info",
  partly_delivered: "warn",
  delivered: "ok",
  closed: "neutral",
};

export function purchaseRequestStatusTone(status: string): ChipTone {
  return STATUS_TONES[status.toLowerCase()] ?? "neutral";
}

export function purchaseRequestStatusLabel(status: string): PurchaseRequestStatusLabelKey {
  return purchaseRequestStatusLabelKey(status);
}
