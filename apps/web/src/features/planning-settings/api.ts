import { openapiRequest } from "@/lib/api/openapi";

export interface PlanningSettings {
  projectId: string;
  timeZone: string;
  dailyReportLockHour: number;
  progressAllowOver100: boolean;
  rowVersion: number;
}

export async function getPlanningSettings(
  projectId: string,
  signal?: AbortSignal,
): Promise<PlanningSettings> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/settings", "get", {
    pathParams: { projectId },
    signal,
  });
  return res.data as unknown as PlanningSettings;
}

export async function updatePlanningSettings(
  projectId: string,
  body: { timeZone: string; dailyReportLockHour: number; progressAllowOver100?: boolean },
  ifMatch?: string,
): Promise<PlanningSettings> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/settings", "put", {
    pathParams: { projectId },
    body,
    ifMatch,
  });
  return res.data as unknown as PlanningSettings;
}
