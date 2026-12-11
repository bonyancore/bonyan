export interface TenantDraft {
  code: string;
  nameAr: string;
  nameEn: string;
  adminEmail: string;
  adminFullNameAr: string;
  adminFullNameEn: string;
  planCode: string;
  baseCurrency: string;
  timeZone: string;
  defaultLocale: string;
  countryCode: string;
}

export type TenantDraftField = keyof TenantDraft;

const CODE_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

export function validateTenantDraft(
  draft: TenantDraft,
): Partial<Record<TenantDraftField, "required" | "invalid" | "nameRequired">> {
  const errors: Partial<Record<TenantDraftField, "required" | "invalid" | "nameRequired">> = {};
  if (!draft.code.trim()) {
    errors.code = "required";
  } else if (!CODE_PATTERN.test(draft.code.trim())) {
    errors.code = "invalid";
  }
  if (!draft.nameAr.trim() && !draft.nameEn.trim()) {
    errors.nameAr = "nameRequired";
  }
  if (!draft.adminEmail.trim()) {
    errors.adminEmail = "required";
  } else if (!EMAIL_PATTERN.test(draft.adminEmail.trim())) {
    errors.adminEmail = "invalid";
  }
  if (!draft.planCode.trim()) {
    errors.planCode = "required";
  }
  return errors;
}

export function isValidDraft(
  errors: Partial<Record<TenantDraftField, string>>,
): boolean {
  return Object.keys(errors).length === 0;
}

export function parseLimitOverrides(text: string): Record<string, number> | null {
  const entries = text
    .split(",")
    .map((part) => part.trim())
    .filter(Boolean);
  if (entries.length === 0) return null;
  const limits: Record<string, number> = {};
  for (const entry of entries) {
    const [key, rawValue] = entry.split("=").map((part) => part.trim());
    const value = Number(rawValue);
    if (!key || !rawValue || !Number.isFinite(value)) {
      return null;
    }
    limits[key] = value;
  }
  return limits;
}

export function parseFeatureList(text: string): string[] | null {
  const items = text
    .split(",")
    .map((part) => part.trim())
    .filter(Boolean);
  return items.length > 0 ? items : null;
}

export function formatLimits(limits: Record<string, number>): string {
  const entries = Object.entries(limits);
  if (entries.length === 0) return "";
  return entries.map(([key, value]) => `${key}=${value}`).join(", ");
}

export interface PlanModuleSelection {
  moduleCode: string;
  included: boolean;
}

export interface PlanPayloadInput {
  nameAr: string;
  nameEn: string;
  tierRank: string;
  isAvailableForNewSubscriptions: boolean;
  modules: PlanModuleSelection[];
}

export function buildPlanModules(
  modules: PlanModuleSelection[],
): { moduleCode: string; included: boolean }[] {
  return modules
    .filter((module) => module.included)
    .map((module) => ({
      moduleCode: module.moduleCode,
      included: true,
    }));
}

export function validatePlanInput(input: PlanPayloadInput): {
  nameAr?: "required";
  tierRank?: "invalid";
} {
  const errors: { nameAr?: "required"; tierRank?: "invalid" } = {};
  if (!input.nameAr.trim()) errors.nameAr = "required";
  if (!Number.isInteger(Number(input.tierRank)) || Number(input.tierRank) < 0) {
    errors.tierRank = "invalid";
  }
  return errors;
}
