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

export async function getPunchItem(id: string, signal?: AbortSignal): Promise<PunchItemDetail> {
  const res = await openapiRequest("/api/v1/closeout/punch-items/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as PunchItemDetail;
}
