import type { ChipProps } from "@/components/ui/chip";

export type ChipTone = NonNullable<ChipProps["tone"]>;

/**
 * Status → tone. Tone never carries meaning alone: the chip always renders its
 * marker plus the translated label, so this stays readable without colour.
 */
const STATUS_TONES: Record<string, ChipTone> = {
  draft: "neutral",
  submitted: "info",
  confirmed: "ok",
  returned: "warn",
  rejected: "danger",
  cancelled: "neutral",
};

const PRIORITY_TONES: Record<string, ChipTone> = {
  normal: "neutral",
  urgent: "warn",
};

/**
 * Literal key unions, so lookups stay type-checked against `messages/*.json`
 * (next-intl only accepts known message keys, not template strings).
 */
export type StatusLabelKey =
  | "statusDraft"
  | "statusSubmitted"
  | "statusConfirmed"
  | "statusReturned"
  | "statusRejected"
  | "statusCancelled";

export type TypeLabelKey = "typeMaterial" | "typeEquipment" | "typeLabour";

export type PriorityLabelKey = "priorityNormal" | "priorityUrgent";

const STATUS_KEYS: Record<string, StatusLabelKey> = {
  draft: "statusDraft",
  submitted: "statusSubmitted",
  confirmed: "statusConfirmed",
  returned: "statusReturned",
  rejected: "statusRejected",
  cancelled: "statusCancelled",
};

const TYPE_KEYS: Record<string, TypeLabelKey> = {
  material: "typeMaterial",
  equipment: "typeEquipment",
  labour: "typeLabour",
};

const PRIORITY_KEYS: Record<string, PriorityLabelKey> = {
  normal: "priorityNormal",
  urgent: "priorityUrgent",
};

export function statusTone(status: string): ChipTone {
  return STATUS_TONES[status] ?? "neutral";
}

export function priorityTone(priority: string): ChipTone {
  return PRIORITY_TONES[priority] ?? "neutral";
}

export function statusLabelKey(status: string): StatusLabelKey {
  return STATUS_KEYS[status] ?? "statusDraft";
}

export function typeLabelKey(type: string): TypeLabelKey {
  return TYPE_KEYS[type] ?? "typeMaterial";
}

export function priorityLabelKey(priority: string): PriorityLabelKey {
  return PRIORITY_KEYS[priority] ?? "priorityNormal";
}