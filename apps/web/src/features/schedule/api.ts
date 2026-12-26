import { openapiRequest } from "@/lib/api/openapi";

export interface Activity {
  id: string;
  scheduleId: string;
  projectId: string;
  workPackageId: string | null;
  zoneId: string | null;
  parentActivityId: string | null;
  wbsCode: string;
  activityCode: string;
  nameAr: string | null;
  nameEn: string | null;
  type: string;
  durationDays: number;
  plannedQuantity: number | null;
  unitCode: string | null;
  plannedStart: string | null;
  plannedFinish: string | null;
  earlyStart: string | null;
  earlyFinish: string | null;
  lateStart: string | null;
  lateFinish: string | null;
  totalFloatDays: number | null;
  isCritical: boolean;
  isPinned: boolean;
  responsibleUserId: string | null;
  rowVersion: number;
}

export interface ActivityDependency {
  id: string;
  predecessorActivityId: string;
  successorActivityId: string;
  type: string;
  lagDays: number;
}

export interface Schedule {
  id: string;
  projectId: string;
  name: string;
  startDate: string;
  dataDate: string;
  finishDate: string | null;
  isDirty: boolean;
  status: string;
  rowVersion: number;
  activities: Activity[];
  dependencies: ActivityDependency[];
}

export interface Baseline {
  id: string;
  projectId: string;
  scheduleId: string;
  baselineNo: string;
  name: string;
  version: number;
  status: string;
  isCurrent: boolean;
  changeReason: string | null;
  reasonCategory: string | null;
  weightBasis: string | null;
  approvedAt: string | null;
  rowVersion: number;
}

export async function getProjectSchedule(
  projectId: string,
  signal?: AbortSignal,
): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/schedule", "get", {
    pathParams: { projectId },
    signal,
  });
  return res.data as unknown as Schedule;
}

export async function createProjectSchedule(
  projectId: string,
  body: { name: string; startDate: string; dataDate: string },
): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/schedule", "post", {
    pathParams: { projectId },
    body,
  });
  return res.data as unknown as Schedule;
}

export async function calculateSchedule(scheduleId: string, ifMatch: string): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}/calculate", "post", {
    pathParams: { scheduleId },
    ifMatch,
  });
  return res.data as Schedule;
}

export async function createActivity(
  scheduleId: string,
  body: {
    wbsCode: string;
    activityCode: string;
    nameAr: string | null;
    nameEn: string | null;
    type: string;
    durationDays: number;
    workPackageId?: string | null;
    plannedStart?: string | null;
    plannedFinish?: string | null;
    plannedQuantity?: number | null;
    unitCode?: string | null;
  },
  ifMatch: string,
): Promise<Activity> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}/activities", "post", {
    pathParams: { scheduleId },
    body: {
      wbsCode: body.wbsCode,
      activityCode: body.activityCode,
      nameAr: body.nameAr,
      nameEn: body.nameEn,
      type: body.type,
      durationDays: body.durationDays,
      workPackageId: body.workPackageId ?? null,
      zoneId: null,
      parentActivityId: null,
      plannedQuantity: body.plannedQuantity ?? null,
      unitCode: body.unitCode ?? null,
      plannedStart: body.plannedStart ?? null,
      plannedFinish: body.plannedFinish ?? null,
      responsibleUserId: null,
    },
    ifMatch,
  });
  return res.data as unknown as Activity;
}

export async function listBaselines(
  projectId: string,
  signal?: AbortSignal,
): Promise<Baseline[]> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/baselines", "get", {
    pathParams: { projectId },
    signal,
  });
  return (res.data as Baseline[]) ?? [];
}

export async function createBaseline(
  projectId: string,
  body: { name: string; changeReason?: string | null },
): Promise<Baseline> {
  const res = await openapiRequest("/api/v1/planning/projects/{projectId}/baselines", "post", {
    pathParams: { projectId },
    body: {
      name: body.name,
      changeReason: body.changeReason ?? null,
      reasonCategory: null,
    },
  });
  return res.data as Baseline;
}

export async function refreshBaseline(baselineId: string, ifMatch: string): Promise<Baseline> {
  const res = await openapiRequest("/api/v1/planning/baselines/{baselineId}/refresh", "post", {
    pathParams: { baselineId },
    ifMatch,
  });
  return res.data as Baseline;
}

export async function approveBaseline(
  baselineId: string,
  changeReason: string | null,
  ifMatch: string,
): Promise<Baseline> {
  const res = await openapiRequest("/api/v1/planning/baselines/{baselineId}/approve", "post", {
    pathParams: { baselineId },
    body: { changeReason },
    ifMatch,
  });
  return res.data as Baseline;
}

export async function cancelBaseline(baselineId: string, ifMatch: string): Promise<Baseline> {
  const res = await openapiRequest("/api/v1/planning/baselines/{baselineId}/cancel", "post", {
    pathParams: { baselineId },
    ifMatch,
  });
  return res.data as Baseline;
}

export interface UpdateActivityInput {
  nameAr: string | null;
  nameEn: string | null;
  durationDays: number;
  plannedQuantity: number | null;
  unitCode: string | null;
  plannedStart: string | null;
  plannedFinish: string | null;
  isPinned: boolean;
  responsibleUserId: string | null;
}

export async function freezeSchedule(scheduleId: string, ifMatch: string): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}/freeze", "post", {
    pathParams: { scheduleId },
    ifMatch,
  });
  return res.data as unknown as Schedule;
}

export async function unfreezeSchedule(scheduleId: string, ifMatch: string): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}/unfreeze", "post", {
    pathParams: { scheduleId },
    ifMatch,
  });
  return res.data as unknown as Schedule;
}

export async function importSchedule(
  scheduleId: string,
  body: { csv: string },
  ifMatch: string,
): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}/import", "post", {
    pathParams: { scheduleId },
    body,
    ifMatch,
  });
  return res.data as unknown as Schedule;
}

export async function updateActivity(
  activityId: string,
  body: UpdateActivityInput,
  ifMatch: string,
): Promise<Activity> {
  const res = await openapiRequest("/api/v1/planning/activities/{activityId}", "patch", {
    pathParams: { activityId },
    body,
    ifMatch,
  });
  return res.data as unknown as Activity;
}

export async function deleteActivity(activityId: string, ifMatch: string): Promise<void> {
  await openapiRequest("/api/v1/planning/activities/{activityId}", "delete", {
    pathParams: { activityId },
    ifMatch,
  });
}

export async function updateSchedule(
  scheduleId: string,
  body: { name: string; startDate: string | null; dataDate: string | null },
  ifMatch: string,
): Promise<Schedule> {
  const res = await openapiRequest("/api/v1/planning/schedules/{scheduleId}", "patch", {
    pathParams: { scheduleId },
    body,
    ifMatch,
  });
  return res.data as unknown as Schedule;
}

export async function createActivityDependency(
  successorActivityId: string,
  body: { predecessorActivityId: string; type: string; lagDays: number },
): Promise<ActivityDependency> {
  const res = await openapiRequest(
    "/api/v1/planning/activities/{successorActivityId}/dependencies",
    "post",
    {
      pathParams: { successorActivityId },
      body,
    },
  );
  return res.data as unknown as ActivityDependency;
}

export async function deleteActivityDependency(
  scheduleId: string,
  dependencyId: string,
  ifMatch: string,
): Promise<void> {
  await openapiRequest(
    "/api/v1/planning/schedules/{scheduleId}/dependencies/{dependencyId}",
    "delete",
    {
      pathParams: { scheduleId, dependencyId },
      ifMatch,
    },
  );
}
