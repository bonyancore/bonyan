import { openapiRequest } from "@/lib/api/openapi";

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
}

export interface TradeScorecardRow {
  workPackageId: string;
  code: string | null;
  nameAr: string | null;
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

export interface BacklogSummaryRow {
  key: string;
  count: number;
  overdueCount: number;
  avgWaitHours: number;
  oldestWaitHours: number;
}

export async function getApprovalBacklogSummary(
  params?: { groupBy?: string; projectId?: string },
  signal?: AbortSignal,
): Promise<BacklogSummaryRow[]> {
  const res = await openapiRequest("/api/v1/reporting/approval-backlog/summary", "get", {
    query: params,
    signal,
  });
  return (res.data as unknown as BacklogSummaryRow[]) ?? [];
}
