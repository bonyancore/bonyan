import { apiRequest } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";
import type { ResponseFor } from "@/lib/api/openapi";

export interface KpiTrends {
  projectId: string;
  asOfDates: string[];
  series: {
    committed: number[];
    paid: number[];
    approvals: number[];
  };
}

export async function getProjectKpiTrends(
  projectId: string,
  weeks?: number,
  signal?: AbortSignal,
): Promise<KpiTrends> {
  const res = await apiRequest<KpiTrends>(
    `/api/v1/reporting/projects/${projectId}/kpi-trends`,
    { query: { weeks }, signal },
  );
  return res.data;
}

export interface ReportingException {
  id: string;
  ruleCode: string;
  category: string;
  severity: string;
  state: string;
  projectId: string;
  workPackageId: string | null;
  refType: string;
  refId: string;
  titleAr: string;
  titleEn: string;
  measureAmount: number | null;
  firstSeenAt: string;
  lastSeenAt: string;
  snoozedUntil: string | null;
  rowVersion: number;
  resolvedAt: string | null;
  resolvedReason: string | null;
  acknowledgedBy?: string | null;
  acknowledgedAt?: string | null;
  dismissedBy?: string | null;
  dismissedReason?: string | null;
  ownerId?: string | null;
  explanation?: string | null;
  dueAt?: string | null;
}

export async function listReportingExceptions(
  params?: { projectId?: string; state?: string; severity?: string; category?: string; limit?: number },
  signal?: AbortSignal,
): Promise<ReportingException[]> {
  const res = await openapiRequest("/api/v1/reporting/exceptions", "get", {
    query: params,
    signal,
  });
  return (res.data as unknown as ReportingException[]) ?? [];
}

export async function acknowledgeReportingException(
  id: string,
  rowVersion: number,
): Promise<ReportingException> {
  const res = await openapiRequest("/api/v1/reporting/exceptions/{id}/acknowledge", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
  });
  return res.data as unknown as ReportingException;
}

export async function dismissReportingException(
  id: string,
  rowVersion: number,
  reason?: string,
): Promise<ReportingException> {
  const res = await openapiRequest("/api/v1/reporting/exceptions/{id}/dismiss", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body: { reason: reason ?? null },
  });
  return res.data as unknown as ReportingException;
}

export async function snoozeReportingException(
  id: string,
  rowVersion: number,
  until: string,
  reason?: string,
): Promise<ReportingException> {
  const res = await openapiRequest("/api/v1/reporting/exceptions/{id}/snooze", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    body: { until, reason: reason ?? null },
  });
  return res.data as unknown as ReportingException;
}

export interface ProjectDashboard {
  projectId: string;
  code: string;
  nameAr: string;
  status: string;
  asOf: string;
  plannedPct: number | null;
  actualPct: number | null;
  tradesLate: number;
  tradesAtRisk: number;
  cost: {
    currency: string;
    budget: number | null;
    committed: number | null;
    accrued: number | null;
    invoiced: number | null;
    paid: number | null;
    cpi: number | null;
    spi: number | null;
    eac: number | null;
    overrun: number | null;
  } | null;
  procurementPipeline?: {
    requested: number;
    ordered: number;
    delivered: number;
    invoiced: number;
  } | null;
}

export interface TradeScorecardRow {
  workPackageId: string;
  code: string | null;
  nameAr: string | null;
  zoneId?: string | null;
  zoneCode?: string | null;
  zoneName?: string | null;
  defaultUnitCode?: string | null;
  status: string;
  statusReasons: string[];
  plannedPct: number | null;
  actualPct: number | null;
  cost: {
    budget: number | null;
    committed: number | null;
    accrued: number | null;
    invoiced: number | null;
    paid: number | null;
    pv: number | null;
    ev: number | null;
    cpi: number | null;
    spi: number | null;
    eac: number | null;
    overrun: number | null;
  } | null;
}

export async function getProjectDashboard(projectId: string, signal?: AbortSignal): Promise<ProjectDashboard> {
  const res = await openapiRequest("/api/v1/reporting/projects/{projectId}/dashboard", "get", {
    pathParams: { projectId },
    signal,
  });
  return res.data as unknown as ProjectDashboard;
}

export async function getTradeScorecard(projectId: string, signal?: AbortSignal): Promise<TradeScorecardRow[]> {
  const res = await openapiRequest("/api/v1/reporting/projects/{projectId}/trade-scorecard", "get", {
    pathParams: { projectId },
    signal,
  });
  return (res.data as unknown as TradeScorecardRow[]) ?? [];
}

export interface ReportingExceptionSummary {
  severity: string;
  category: string;
  count: number;
}

export type CompanyPortfolio = ResponseFor<"/api/v1/company/portfolio", "get">;

export async function getCompanyPortfolio(
  params?: {
    period?: string;
    from?: string;
    to?: string;
    projectStatus?: string;
    search?: string;
    page?: number;
    pageSize?: number;
    sortBy?: string;
    sortDirection?: string;
  },
  signal?: AbortSignal,
): Promise<CompanyPortfolio> {
  const res = await openapiRequest("/api/v1/company/portfolio", "get", {
    query: params,
    signal,
  });
  return res.data as unknown as CompanyPortfolio;
}

export async function getReportingExceptionSummary(
  params?: { projectId?: string },
  signal?: AbortSignal,
): Promise<ReportingExceptionSummary[]> {
  const res = await openapiRequest("/api/v1/reporting/exceptions/summary", "get", {
    query: params,
    signal,
  });
  return (res.data as unknown as ReportingExceptionSummary[]) ?? [];
}

export async function getReportingException(id: string, signal?: AbortSignal): Promise<ReportingException> {
  const res = await openapiRequest("/api/v1/reporting/exceptions/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as ReportingException;
}

export async function getTradeScorecardRow(projectId: string, workPackageId: string, signal?: AbortSignal): Promise<TradeScorecardRow> {
  const res = await openapiRequest("/api/v1/reporting/projects/{projectId}/trade-scorecard/{workPackageId}", "get", {
    pathParams: { projectId, workPackageId },
    signal,
  });
  return res.data as unknown as TradeScorecardRow;
}

export interface ProjectExceptionRule {
  ruleCode: string;
  category: string;
  nameAr: string;
  nameEn: string;
  isEnabled: boolean;
  threshold1: number;
  threshold2: number | null;
  isOverridden: boolean;
  overrideReason: string | null;
}

export interface ExceptionRuleOverrideInput {
  ruleCode: string;
  isEnabled: boolean | null;
  threshold1: number | null;
  threshold2: number | null;
  reason: string | null;
}

export async function getProjectExceptionRules(projectId: string, signal?: AbortSignal): Promise<ProjectExceptionRule[]> {
  const res = await openapiRequest("/api/v1/reporting/projects/{projectId}/exception-rules", "get", {
    pathParams: { projectId },
    signal,
  });
  return (res.data as unknown as ProjectExceptionRule[]) ?? [];
}

export async function updateProjectExceptionRules(
  projectId: string,
  rules: ExceptionRuleOverrideInput[],
  signal?: AbortSignal,
): Promise<ProjectExceptionRule[]> {
  const res = await openapiRequest("/api/v1/reporting/projects/{projectId}/exception-rules", "put", {
    pathParams: { projectId },
    body: { rules },
    signal,
  });
  return (res.data as unknown as ProjectExceptionRule[]) ?? [];
}