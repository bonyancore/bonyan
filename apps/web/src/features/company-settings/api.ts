import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

export interface CompanySettingsDto {
  legalNameAr?: string | null;
  legalNameEn?: string | null;
  tradeName?: string | null;
  commercialRegisterNo?: string | null;
  taxRegistrationNo?: string | null;
  taxOffice?: string | null;
  addressAr?: string | null;
  addressEn?: string | null;
  city?: string | null;
  governorate?: string | null;
  countryCode?: string | null;
  phone?: string | null;
  email?: string | null;
  website?: string | null;
  baseCurrency?: string | null;
}

export interface CurrencyItem {
  code: string;
  nameAr?: string | null;
  nameEn?: string | null;
  symbol?: string | null;
  decimalPlaces?: number | null;
  isActive?: boolean;
}

export interface TaxCodeItem {
  id: string;
  code: string;
  nameAr?: string | null;
  nameEn?: string | null;
  taxType?: string | null;
  currentRatePct?: number | null;
  isActive?: boolean;
}

export interface FiscalYearItem {
  id: string;
  name?: string | null;
  code?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  status?: string | null;
}

export interface HolidayItem {
  id: string;
  nameAr?: string | null;
  nameEn?: string | null;
  date?: string | null;
}

export type UpdateCompanySettingsBody = RequestBodyFor<
  "/api/v1/core/company-settings",
  "patch"
>;

export async function getCompanySettings(signal?: AbortSignal): Promise<CompanySettingsDto> {
  const res = await openapiRequest("/api/v1/core/company-settings", "get", { signal });
  return (res.data as unknown as CompanySettingsDto) ?? {};
}

export async function updateCompanySettings(
  body: UpdateCompanySettingsBody,
): Promise<CompanySettingsDto> {
  const res = await openapiRequest("/api/v1/core/company-settings", "patch", { body });
  return (res.data as unknown as CompanySettingsDto) ?? {};
}

export async function listCurrencies(signal?: AbortSignal): Promise<CurrencyItem[]> {
  const res = await openapiRequest("/api/v1/core/currencies", "get", { signal });
  const raw = res.data as unknown as CurrencyItem[] | { items?: CurrencyItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function listTaxCodes(signal?: AbortSignal): Promise<TaxCodeItem[]> {
  const res = await openapiRequest("/api/v1/core/tax-codes", "get", { signal });
  const raw = res.data as unknown as TaxCodeItem[] | { items?: TaxCodeItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function listFiscalYears(signal?: AbortSignal): Promise<FiscalYearItem[]> {
  const res = await openapiRequest("/api/v1/core/fiscal-years", "get", { signal });
  const raw = res.data as unknown as FiscalYearItem[] | { items?: FiscalYearItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function listHolidays(signal?: AbortSignal): Promise<HolidayItem[]> {
  const res = await openapiRequest("/api/v1/core/holidays", "get", { signal });
  const raw = res.data as unknown as HolidayItem[] | { items?: HolidayItem[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}
