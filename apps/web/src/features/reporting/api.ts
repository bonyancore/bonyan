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
