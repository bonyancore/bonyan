export interface PolicyStepSummary {
  order: number;
  approverSource: string;
}

export interface PolicyTitleInput {
  recordType: string;
  minAmount: number;
  maxAmount: number | null;
  locale: string;
}

const RECORD_TYPE_LABELS: Record<string, { ar: string; en: string }> = {
  purchase_order: { ar: "أوامر الشراء", en: "Purchase orders" },
  payment_certificate: { ar: "مستخلصات العميل", en: "Payment certificates" },
  change_order: { ar: "أوامر التغيير", en: "Change orders" },
  site_request: { ar: "طلبات الموقع", en: "Site requests" },
  invoice: { ar: "الفواتير", en: "Invoices" },
  contract: { ar: "العقود", en: "Contracts" },
  purchase_request: { ar: "طلبات الشراء", en: "Purchase requests" },
  subcontract_certificate: { ar: "مستخلصات المقاولين", en: "Subcontract certificates" },
};

const ROLE_LABELS: Record<string, { ar: string; en: string }> = {
  project_manager: { ar: "مدير المشروع", en: "Project Manager" },
  finance_controller: { ar: "المراقب المالي", en: "Finance Controller" },
  procurement_officer: { ar: "مسؤول المشتريات", en: "Procurement Officer" },
  owner_executive: { ar: "المدير التنفيذي", en: "Owner Executive" },
  tenant_admin: { ar: "مدير النظام", en: "Tenant Admin" },
  site_engineer: { ar: "مهندس الموقع", en: "Site Engineer" },
  quantity_surveyor: { ar: "مهندس الكميات", en: "Quantity Surveyor" },
};

export function getRecordTypeLabel(recordType: string, locale: string): string {
  const entry = RECORD_TYPE_LABELS[recordType];
  if (!entry) {
    return recordType;
  }
  return locale === "ar" ? entry.ar : entry.en;
}

export function getRoleDisplayLabel(
  roleCode: string,
  locale: string,
  roleMap?: ReadonlyMap<string, { nameAr?: string | null; nameEn?: string | null; name?: string | null }>,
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
  const builtIn = ROLE_LABELS[roleCode];
  if (builtIn) {
    return locale === "ar" ? builtIn.ar : builtIn.en;
  }
  return roleCode;
}

function formatAmount(value: number): string {
  return new Intl.NumberFormat("en-US", {
    maximumFractionDigits: 0,
  }).format(value);
}

export function formatPolicyTitle(input: PolicyTitleInput): string {
  const recordLabel = getRecordTypeLabel(input.recordType, input.locale);
  const isAr = input.locale === "ar";

  if (input.minAmount === 0 && input.maxAmount !== null) {
    return isAr
      ? `${recordLabel} حتى ${formatAmount(input.maxAmount)}`
      : `${recordLabel} up to ${formatAmount(input.maxAmount)}`;
  }

  if (input.minAmount > 0 && input.maxAmount !== null) {
    return isAr
      ? `من ${formatAmount(input.minAmount)} إلى ${formatAmount(input.maxAmount)}`
      : `From ${formatAmount(input.minAmount)} to ${formatAmount(input.maxAmount)}`;
  }

  if (input.minAmount > 0 && input.maxAmount === null) {
    return isAr
      ? `فوق ${formatAmount(input.minAmount)}`
      : `Above ${formatAmount(input.minAmount)}`;
  }

  return recordLabel;
}

export function formatPolicySentence(
  steps: readonly PolicyStepSummary[],
  locale: string,
  roleMap?: ReadonlyMap<string, { nameAr?: string | null; nameEn?: string | null; name?: string | null }>,
): string {
  const isAr = locale === "ar";
  if (steps.length === 0) {
    return isAr ? "عدد الخطوات لم يُحسم بعد." : "Approval steps not set yet.";
  }

  const ordered = [...steps].sort((a, b) => a.order - b.order);
  const labels = ordered.map((s) => getRoleDisplayLabel(s.approverSource, locale, roleMap));

  if (labels.length === 1) {
    return isAr
      ? `يعتمدها ${labels[0]}. خطوة واحدة.`
      : `Approved by ${labels[0]}. Single step.`;
  }

  const joined = isAr ? labels.join(" ثم ") : labels.join(" then ");
  return `${joined}.`;
}
