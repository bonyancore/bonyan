import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";

export type TaskSummaryDto = components["schemas"]["TaskSummaryDto"];
export type TaskListResponse = components["schemas"]["TaskListResponse"];
export type TaskColumnCounts = components["schemas"]["TaskColumnCounts"];
export type TaskCommentDto = components["schemas"]["TaskCommentDto"];
export type CreateTaskRequest = components["schemas"]["CreateTaskRequest"];
export type CreateTaskCommentRequest = components["schemas"]["CreateTaskCommentRequest"];
export type UpdateTaskCommentRequest = components["schemas"]["UpdateTaskCommentRequest"];

export type TaskListQuery = {
  status?: string;
  kind?: string;
  projectId?: string;
  dueBefore?: string;
  assigneeId?: string;
  module?: string;
  completedToday?: boolean;
  search?: string;
  cursor?: string;
  limit?: number;
};

export async function listTasks(
  query: TaskListQuery,
  signal?: AbortSignal,
): Promise<TaskListResponse> {
  const res = await openapiRequest("/api/v1/platform/tasks", "get", {
    query,
    signal,
  });
  return res.data as TaskListResponse;
}

export async function getTask(id: string, signal?: AbortSignal): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as TaskSummaryDto;
}

export async function createTask(body: CreateTaskRequest): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks", "post", {
    body,
    idempotent: true,
  });
  return res.data as TaskSummaryDto;
}

export async function startTask(id: string, rowVersion: number | string): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/start", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
  });
  return res.data as TaskSummaryDto;
}

export async function completeTask(
  id: string,
  rowVersion: number | string,
  note?: string,
): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/complete", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
    body: { note: note ?? null },
  });
  return res.data as TaskSummaryDto;
}

export async function snoozeTask(
  id: string,
  rowVersion: number | string,
  snoozedUntil: string,
  reason?: string,
): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/snooze", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
    body: { snoozedUntil, reason: reason ?? null },
  });
  return res.data as TaskSummaryDto;
}

export async function resumeTask(id: string, rowVersion: number | string): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/resume", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
  });
  return res.data as TaskSummaryDto;
}

export async function reassignTask(
  id: string,
  rowVersion: number | string,
  assigneeId: string,
): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/reassign", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
    body: { assigneeId },
  });
  return res.data as TaskSummaryDto;
}

export async function cancelTask(
  id: string,
  rowVersion: number | string,
  reason?: string,
): Promise<TaskSummaryDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/cancel", "post", {
    pathParams: { id },
    ifMatch: String(rowVersion),
    idempotent: true,
    body: { reason: reason ?? null },
  });
  return res.data as TaskSummaryDto;
}

export async function listTaskComments(
  id: string,
  signal?: AbortSignal,
): Promise<TaskCommentDto[]> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/comments", "get", {
    pathParams: { id },
    signal,
  });
  const data = res.data as components["schemas"]["TaskCommentListResponse"];
  return data?.items ?? [];
}

export async function createTaskComment(
  id: string,
  body: CreateTaskCommentRequest,
): Promise<TaskCommentDto> {
  const res = await openapiRequest("/api/v1/platform/tasks/{id}/comments", "post", {
    pathParams: { id },
    body,
    idempotent: true,
  });
  return res.data as TaskCommentDto;
}

export async function editTaskComment(
  id: string,
  commentId: string,
  body: UpdateTaskCommentRequest,
): Promise<TaskCommentDto> {
  const res = await openapiRequest(
    "/api/v1/platform/tasks/{id}/comments/{commentId}",
    "patch",
    {
      pathParams: { id, commentId },
      body,
      idempotent: true,
    },
  );
  return res.data as TaskCommentDto;
}

export async function deleteTaskComment(id: string, commentId: string): Promise<void> {
  await openapiRequest("/api/v1/platform/tasks/{id}/comments/{commentId}", "delete", {
    pathParams: { id, commentId },
    idempotent: true,
  });
}
