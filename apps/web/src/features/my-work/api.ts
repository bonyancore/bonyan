import { apiRequest } from "@/lib/api/client";
import type { ApprovalInboxItem } from "@/features/approvals/api";
import type { ReportingException } from "@/features/reporting/api";
import type { NotificationDto } from "@/features/notifications/api";

export interface MyWorkResponse {
  approvals: ApprovalInboxItem[];
  exceptions: ReportingException[];
  notifications: NotificationDto[];
}

export async function getMyWork(signal?: AbortSignal): Promise<MyWorkResponse> {
  const res = await apiRequest<MyWorkResponse>("/api/v1/platform/my-work", { signal });
  const raw = res.data as unknown as Partial<MyWorkResponse> | undefined;
  return {
    approvals: Array.isArray(raw?.approvals) ? raw.approvals : [],
    exceptions: Array.isArray(raw?.exceptions) ? raw.exceptions : [],
    notifications: Array.isArray(raw?.notifications) ? raw.notifications : [],
  };
}
