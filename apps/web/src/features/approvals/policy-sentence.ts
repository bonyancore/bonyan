import type { useTranslations } from "next-intl";
import { formatNumber } from "@/lib/format";

export type ApprovalsTranslator = ReturnType<typeof useTranslations<"approvals">>;

export interface PolicyStepSummary {
  order: number;
  approverSource: string;
}

export interface PolicyTitleInput {
  recordType: string;
  minAmount: number;
  maxAmount: number | null;
  locale: string;
  numerals?: string | null;
  t: ApprovalsTranslator;
}

const KNOWN_RECORD_TYPES = new Set([
  "procurement.purchase_order",
  "procurement.purchase_request",
  "purchase_order",
  "payment_certificate",
  "change_order",
  "site_request",
  "invoice",
  "contract",
  "purchase_request",
  "subcontract_certificate",
]);

const KNOWN_ROLES = new Set([
  "tenant_admin",
  "owner_executive",
  "project_manager",
  "superintendent",
  "foreman",
  "procurement_officer",
  "finance_controller",
  "cost_qs_engineer",
  "contracts_manager",
  "document_controller",
  "qa_qc_engineer",
  "safety_officer",
  "estimator",
  "supplier_user",
  "subcontractor_user",
  "client_user",
]);

export function getRecordTypeLabel(recordType: string, t: ApprovalsTranslator): string {
  if (!KNOWN_RECORD_TYPES.has(recordType)) {
    return recordType;
  }
  // The stored record type is module-qualified (for example "procurement.purchase_order"),
  // while the message catalog keys stay short ("purchase_order").
  const labelKey = recordType.replace(/^procurement\./, "");
  return t(`recordTypes.${labelKey}` as never);
}

export function getRoleDisplayLabel(
  roleCode: string,
  locale: string,
  t: ApprovalsTranslator,
  roleMap?: ReadonlyMap<
    string,
    { nameAr?: string | null; nameEn?: string | null; name?: string | null }
  >,
): string {
  const custom = roleMap?.get(roleCode);
  if (custom) {
    const resolved =
      locale === "ar"
        ? (custom.nameAr ?? custom.name ?? custom.nameEn)
        : (custom.nameEn ?? custom.name ?? custom.nameAr);
    if (resolved) {
      return resolved;
    }
  }
  if (KNOWN_ROLES.has(roleCode)) {
    return t(`roles.${roleCode}` as never);
  }
  return roleCode;
}

export function formatPolicyTitle(input: PolicyTitleInput): string {
  const recordLabel = getRecordTypeLabel(input.recordType, input.t);
  const fmtOpts = { locale: input.locale, numerals: input.numerals };

  if (input.minAmount === 0 && input.maxAmount !== null) {
    return input.t("sentence.titleUpTo", {
      record: recordLabel,
      max: formatNumber(input.maxAmount, fmtOpts),
    });
  }

  if (input.minAmount > 0 && input.maxAmount !== null) {
    return input.t("sentence.titleRange", {
      record: recordLabel,
      min: formatNumber(input.minAmount, fmtOpts),
      max: formatNumber(input.maxAmount, fmtOpts),
    });
  }

  if (input.minAmount > 0 && input.maxAmount === null) {
    return input.t("sentence.titleAbove", {
      record: recordLabel,
      min: formatNumber(input.minAmount, fmtOpts),
    });
  }

  return recordLabel;
}

export function formatPolicySentence(
  steps: readonly PolicyStepSummary[],
  locale: string,
  t: ApprovalsTranslator,
  roleMap?: ReadonlyMap<
    string,
    { nameAr?: string | null; nameEn?: string | null; name?: string | null }
  >,
): string {
  if (steps.length === 0) {
    return t("sentence.stepsEmpty");
  }

  const ordered = [...steps].sort((a, b) => a.order - b.order);
  const labels = ordered.map((s) =>
    getRoleDisplayLabel(s.approverSource, locale, t, roleMap),
  );

  if (labels.length === 1) {
    return t("sentence.singleStep", { role: labels[0] });
  }

  const joined = labels.join(t("sentence.thenJoiner"));
  return t("sentence.multiStep", { roles: joined });
}

export function getApprovalStatusMeta(
  status: string,
  t: ApprovalsTranslator,
): { label: string; tone: "ok" | "warn" | "danger" | "info" | "neutral" } {
  const normalized = status.toLowerCase();
  if (normalized === "approved") {
    return { label: t("statuses.approved"), tone: "ok" };
  }
  if (normalized === "rejected") {
    return { label: t("statuses.rejected"), tone: "danger" };
  }
  if (normalized === "cancelled") {
    return { label: t("statuses.cancelled"), tone: "neutral" };
  }
  if (normalized === "expired") {
    return { label: t("statuses.expired"), tone: "info" };
  }
  return { label: t("statuses.pending"), tone: "warn" };
}
