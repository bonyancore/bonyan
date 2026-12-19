import { openapiRequest } from "@/lib/api/openapi";

export interface DailyReport {
  id: string;
  reportNo: string;
  projectId: string;
  reportDate: string;
  authorId: string;
  weather: string | null;
  manpowerTotal: number;
  workStopped: boolean;
  summaryNote: string | null;
  reviewNote: string | null;
  status: string;
  isLate: boolean;
  submittedAt: string | null;
  reviewedBy: string | null;
  lockedAt: string | null;
  rowVersion: number;
}

export async function listDailyReports(
  projectId: string,
  signal?: AbortSignal,
): Promise<DailyReport[]> {
  const res = await openapiRequest("/api/v1/planning/daily-reports", "get", {
    query: { projectId } as never,
    signal,
  });
  return (res.data as unknown as DailyReport[]) ?? [];
}

export async function createDailyReport(projectId: string, reportDate: string): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports", "post", {
    body: { projectId, reportDate },
  });
  return res.data as unknown as DailyReport;
}

export async function editDailyReport(
  id: string,
  body: { weather: string | null; manpowerTotal: number; workStopped: boolean; summaryNote: string | null },
  ifMatch: string,
): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports/{id}", "put", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as DailyReport;
}

export async function submitDailyReport(id: string, ifMatch: string): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports/{id}/submit", "post", {
    pathParams: { id },
    ifMatch,
  });
  return res.data as unknown as DailyReport;
}

export async function reviewDailyReport(
  id: string,
  note: string | null,
  ifMatch: string,
): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports/{id}/review", "post", {
    pathParams: { id },
    body: { note },
    ifMatch,
  });
  return res.data as unknown as DailyReport;
}

export async function reopenDailyReport(
  id: string,
  note: string | null,
  ifMatch: string,
): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports/{id}/reopen", "post", {
    pathParams: { id },
    body: { note },
    ifMatch,
  });
  return res.data as unknown as DailyReport;
}

export async function returnDailyReport(
  id: string,
  note: string | null,
  ifMatch: string,
): Promise<DailyReport> {
  const res = await openapiRequest("/api/v1/planning/daily-reports/{id}/return", "post", {
    pathParams: { id },
    body: { note },
    ifMatch,
  });
  return res.data as unknown as DailyReport;
}
