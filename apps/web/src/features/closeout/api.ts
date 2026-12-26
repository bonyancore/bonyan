import { openapiRequest } from "@/lib/api/openapi";

export interface PunchItemDetail {
  id: string;
  punchNo: string;
  projectId: string;
  workPackageId: string | null;
  title: string;
  description: string | null;
  severity: string;
  isCritical: boolean;
  phase: string;
  status: string;
  closureKind: string | null;
  closedAt: string | null;
  closedBy: string | null;
  createdAt: string;
  rowVersion: number;
}

export async function listPunchItems(
  params: { projectId: string; status?: string; phase?: string },
  signal?: AbortSignal,
): Promise<PunchItemDetail[]> {
  const res = await openapiRequest("/api/v1/closeout/punch-items", "get", {
    query: {
      projectId: params.projectId,
      status: params.status || undefined,
      phase: params.phase || undefined,
    },
    signal,
  });
  return (res.data as unknown as PunchItemDetail[]) ?? [];
}

export async function getPunchItem(id: string, signal?: AbortSignal): Promise<PunchItemDetail> {
  const res = await openapiRequest("/api/v1/closeout/punch-items/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as PunchItemDetail;
}

export async function raisePunchItem(body: {
  projectId: string;
  workPackageId: string | null;
  title: string;
  description: string | null;
  severity: string;
  isCritical: boolean;
  phase: string;
}): Promise<PunchItemDetail> {
  const res = await openapiRequest("/api/v1/closeout/punch-items", "post", {
    body,
  });
  return res.data as unknown as PunchItemDetail;
}

export async function closePunchItem(id: string): Promise<PunchItemDetail> {
  const res = await openapiRequest("/api/v1/closeout/punch-items/{id}/close", "post", {
    pathParams: { id },
  });
  return res.data as unknown as PunchItemDetail;
}

export async function completeHandoverPackage(body: {
  projectId: string;
  contractId: string | null;
  handoverType: string;
  handoverCompletedOn: string;
  openCriticalCount: number;
  openCount: number;
}): Promise<unknown> {
  const res = await openapiRequest("/api/v1/closeout/handover-packages/complete", "post", {
    body,
  });
  return res.data;
}
