import { openapiRequest } from "@/lib/api/openapi";

export interface CurrencyItem {
  code: string;
  nameAr: string;
  nameEn: string;
  symbol?: string | null;
  decimals: number;
  isEnabled: boolean;
}

export interface TaxCodeItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  taxType: string;
  appliesTo: string;
  isRecoverable: boolean;
  isDefault: boolean;
  isActive?: boolean;
}

export interface ExchangeRateItem {
  id: string;
  fromCurrency: string;
  toCurrency: string;
  rateType: string;
  rate: number;
  rateDate: string;
  sourceKind?: string;
}

export interface HolidayItem {
  id: string;
  scope: string;
  holidayDate: string;
  kind: string;
  nameAr: string;
  nameEn: string;
  projectId?: string | null;
}

export interface UnitItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  dimension: string;
  sortOrder: number;
  quantityDecimals: number;
  isActive?: boolean;
  rowVersion?: number;
}

export interface TradeItem {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  primaryUnitCode: string;
  defaultProgressMethod: string;
}

export interface NumberSeriesItem {
  code: string;
  format?: string | null;
  padding?: number | null;
  nextValue?: number | null;
  rowVersion?: number;
}

export interface DeadOutboxMessage {
  id: string;
  eventType?: string | null;
  aggregateType?: string | null;
  error?: string | null;
  attempts?: number | null;
  failedAt?: string | null;
}

function asArray<T>(raw: unknown): T[] {
  if (Array.isArray(raw)) return raw as T[];
  const items = (raw as { items?: unknown } | null)?.items;
  return Array.isArray(items) ? (items as T[]) : [];
}

export async function listCurrencies(signal?: AbortSignal): Promise<CurrencyItem[]> {
  const res = await openapiRequest("/api/v1/core/currencies", "get", { signal });
  return asArray<CurrencyItem>(res.data);
}

export function upsertCurrency(body: {
  code: string;
  nameAr: string;
  nameEn: string;
  symbol?: string | null;
  decimals: number;
  isEnabled: boolean;
}) {
  return openapiRequest("/api/v1/core/currencies", "post", { body });
}

export async function listTaxCodes(signal?: AbortSignal): Promise<TaxCodeItem[]> {
  const res = await openapiRequest("/api/v1/core/tax-codes", "get", { signal });
  return asArray<TaxCodeItem>(res.data);
}

export function createTaxCode(body: {
  code: string;
  nameAr: string;
  nameEn: string;
  taxType: string;
  appliesTo: string;
  isRecoverable: boolean;
  isDefault: boolean;
  initialRatePercent?: number | null;
  effectiveFrom?: string | null;
}) {
  return openapiRequest("/api/v1/core/tax-codes", "post", { body });
}

export async function listExchangeRates(signal?: AbortSignal): Promise<ExchangeRateItem[]> {
  const res = await openapiRequest("/api/v1/core/exchange-rates", "get", { signal });
  return asArray<ExchangeRateItem>(res.data);
}

export function createExchangeRate(body: {
  fromCurrency: string;
  toCurrency: string;
  rateType: string;
  rate: number;
  rateDate: string;
  sourceKind: string;
}) {
  return openapiRequest("/api/v1/core/exchange-rates", "post", { body });
}

export async function listHolidays(signal?: AbortSignal): Promise<HolidayItem[]> {
  const res = await openapiRequest("/api/v1/core/holidays", "get", { signal });
  return asArray<HolidayItem>(res.data);
}

export function createHoliday(body: {
  scope: string;
  holidayDate: string;
  kind: string;
  nameAr: string;
  nameEn: string;
}) {
  return openapiRequest("/api/v1/core/holidays", "post", { body });
}

export function deleteHoliday(id: string) {
  return openapiRequest("/api/v1/core/holidays/{id}", "delete", { pathParams: { id } });
}

export async function listAdminUnits(signal?: AbortSignal): Promise<UnitItem[]> {
  const res = await openapiRequest("/api/v1/core/units", "get", { signal });
  return asArray<UnitItem>(res.data);
}

export function createUnit(body: {
  code: string;
  nameAr: string;
  nameEn: string;
  dimension: string;
  sortOrder: number;
  quantityDecimals: number;
}) {
  return openapiRequest("/api/v1/core/units", "post", { body });
}

export function deactivateUnit(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/units/{id}/deactivate", "post", { pathParams: { id }, ifMatch });
}

export function reactivateUnit(id: string, ifMatch?: string) {
  return openapiRequest("/api/v1/core/units/{id}/reactivate", "post", { pathParams: { id }, ifMatch });
}

export async function listTrades(signal?: AbortSignal): Promise<TradeItem[]> {
  const res = await openapiRequest("/api/v1/core/trades", "get", { signal });
  return asArray<TradeItem>(res.data);
}

export function createTrade(body: {
  code: string;
  nameAr: string;
  nameEn: string;
  primaryUnitCode: string;
  defaultProgressMethod: string;
  isTimeRelated: boolean;
  isOptional: boolean;
}) {
  return openapiRequest("/api/v1/core/trades", "post", { body });
}

export async function listNumberSeries(signal?: AbortSignal): Promise<NumberSeriesItem[]> {
  const res = await openapiRequest("/api/v1/platform/number-series", "get", { signal });
  return asArray<NumberSeriesItem>(res.data);
}

export function updateNumberSeries(
  code: string,
  body: { format: string | null; padding: number | null; startAt: number | null; reason: string | null },
) {
  return openapiRequest("/api/v1/platform/number-series/{code}", "patch", {
    pathParams: { code },
    body,
  });
}

export async function listDeadOutboxMessages(signal?: AbortSignal): Promise<DeadOutboxMessage[]> {
  const res = await openapiRequest("/api/v1/platform/outbox/dead", "get", { signal });
  return asArray<DeadOutboxMessage>(res.data);
}

export function replayDeadOutboxMessage(id: string, reason: string) {
  return openapiRequest("/api/v1/platform/outbox/dead/{id}/replay", "post", {
    pathParams: { id },
    body: { reason },
  });
}

export function discardDeadOutboxMessage(id: string, note: string) {
  return openapiRequest("/api/v1/platform/outbox/dead/{id}/discard", "post", {
    pathParams: { id },
    body: { note },
  });
}
