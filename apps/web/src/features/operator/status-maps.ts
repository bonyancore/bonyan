"use client";

import { useTranslations } from "next-intl";

export type TenantStatus = "provisioning" | "active" | "trial" | "suspended" | "unknown";
export type EntitlementStatus =
  | "NotEnabled"
  | "Trial"
  | "Active"
  | "ReadOnly"
  | "Suspended"
  | "Unknown";
export type PlanChangeOutcomeStatus =
  | "Applied"
  | "PendingConfirmation"
  | "UsageVerificationUnavailable"
  | "ExceedsUsage";
export type ChipTone = "neutral" | "primary" | "ok" | "warn" | "danger" | "info" | "ai";

interface StatusEntry {
  label: string;
  tone: ChipTone;
}

export function useTenantStatusMap() {
  const t = useTranslations("operator");
  return {
    provisioning: { label: t("statusProvisioning"), tone: "warn" },
    active: { label: t("statusActive"), tone: "ok" },
    trial: { label: t("statusTrial"), tone: "primary" },
    suspended: { label: t("statusSuspended"), tone: "danger" },
    unknown: { label: t("statusUnknown"), tone: "neutral" },
  } satisfies Record<TenantStatus, StatusEntry>;
}

export function useEntitlementStatusMap() {
  const t = useTranslations("operator");
  return {
    NotEnabled: { label: t("statusNotEnabled"), tone: "neutral" },
    Trial: { label: t("statusTrial"), tone: "primary" },
    Active: { label: t("statusActive"), tone: "ok" },
    ReadOnly: { label: t("statusReadOnly"), tone: "warn" },
    Suspended: { label: t("statusSuspended"), tone: "danger" },
    Unknown: { label: t("statusUnknown"), tone: "neutral" },
  } satisfies Record<EntitlementStatus, StatusEntry>;
}

export function usePlanChangeOutcomeMap() {
  const t = useTranslations("operator");
  return {
    Applied: { label: t("outcomeApplied"), tone: "ok" },
    PendingConfirmation: { label: t("outcomePendingConfirm"), tone: "warn" },
    UsageVerificationUnavailable: { label: t("outcomeUsageUnavailable"), tone: "warn" },
    ExceedsUsage: { label: t("outcomeExceedsUsage"), tone: "danger" },
  } satisfies Record<PlanChangeOutcomeStatus, StatusEntry>;
}

export function getTenantStatus(status: string): TenantStatus {
  switch (status.toLowerCase()) {
    case "provisioning":
      return "provisioning";
    case "active":
      return "active";
    case "trial":
      return "trial";
    case "suspended":
      return "suspended";
    default:
      return "unknown";
  }
}

export function getEntitlementStatus(status: string): EntitlementStatus {
  switch (status) {
    case "NotEnabled":
      return "NotEnabled";
    case "Trial":
      return "Trial";
    case "Active":
      return "Active";
    case "ReadOnly":
      return "ReadOnly";
    case "Suspended":
      return "Suspended";
    default:
      return "Unknown";
  }
}

export function getPlanChangeKind(status: string): PlanChangeOutcomeStatus {
  switch (status) {
    case "Applied":
      return "Applied";
    case "PendingConfirmation":
      return "PendingConfirmation";
    case "UsageVerificationUnavailable":
      return "UsageVerificationUnavailable";
    case "ExceedsUsage":
      return "ExceedsUsage";
    default:
      return "Applied";
  }
}

export function getDaysRemaining(endsOn?: string | null): number | undefined {
  if (!endsOn) return undefined;
  const end = new Date(endsOn);
  if (Number.isNaN(end.getTime())) return undefined;
  const days = Math.ceil((end.getTime() - Date.now()) / 86_400_000);
  return Math.max(0, days);
}
