import type { ApiResponse } from "@/lib/api/client";
import {
  openapiRequest,
  type QueryParamsFor,
  type RequestBodyFor,
} from "@/lib/api/openapi";

export interface ProjectSummary {
  id: string;
  code: string;
  nameAr: string;
  nameEn?: string | null;
  projectType: string;
  contractCurrency: string;
  status: string;
  plannedStartDate?: string | null;
  plannedEndDate?: string | null;
}

export interface ListProjectsResponse {
  items: ProjectSummary[];
  nextCursor?: string | null;
}

export interface ProjectSetupStepItem {
  stepKey: string;
  status: string;
  completedAt?: string | null;
  skipReason?: string | null;
}

export interface ReadinessCheckItem {
  checkKey: string;
  stepKey: string;
  severity: string;
  result: string;
  messageCode: string;
  isBlocker: boolean;
}

export interface ProjectReadinessResponse {
  canActivate: boolean;
  hasBlockers: boolean;
  checks?: ReadinessCheckItem[];
}

export type ListProjectsParams = QueryParamsFor<"/api/v1/core/projects", "get">;
export type CreateProjectBody = RequestBodyFor<"/api/v1/core/projects", "post">;
export type UpdateProjectBody = RequestBodyFor<"/api/v1/core/projects/{id}", "patch">;

export type ProjectLifecycleAction =
  | "start-setup"
  | "activate"
  | "hold"
  | "resume"
  | "begin-closing"
  | "close"
  | "reopen"
  | "cancel";

export async function listProjects(
  query?: ListProjectsParams,
  signal?: AbortSignal,
): Promise<ApiResponse<ListProjectsResponse>> {
  return openapiRequest("/api/v1/core/projects", "get", { query, signal }) as unknown as Promise<
    ApiResponse<ListProjectsResponse>
  >;
}

export async function createProject(
  body: CreateProjectBody,
): Promise<ApiResponse<ProjectSummary>> {
  return openapiRequest("/api/v1/core/projects", "post", { body }) as unknown as Promise<
    ApiResponse<ProjectSummary>
  >;
}

export async function getProject(
  id: string,
  signal?: AbortSignal,
): Promise<ApiResponse<ProjectSummary>> {
  return openapiRequest("/api/v1/core/projects/{id}", "get", {
    pathParams: { id },
    signal,
  }) as unknown as Promise<ApiResponse<ProjectSummary>>;
}

export async function updateProject(
  id: string,
  body: UpdateProjectBody,
  ifMatch: string,
) {
  return openapiRequest("/api/v1/core/projects/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
}

export function startProjectSetup(id: string) {
  return openapiRequest("/api/v1/core/projects/{id}/start-setup", "post", {
    pathParams: { id },
  });
}

export function activateProject(
  id: string,
  body: RequestBodyFor<"/api/v1/core/projects/{id}/activate", "post">,
) {
  return openapiRequest("/api/v1/core/projects/{id}/activate", "post", {
    pathParams: { id },
    body,
  });
}

export function holdProject(
  id: string,
  body: RequestBodyFor<"/api/v1/core/projects/{id}/hold", "post">,
) {
  return openapiRequest("/api/v1/core/projects/{id}/hold", "post", {
    pathParams: { id },
    body,
  });
}

export function resumeProject(id: string) {
  return openapiRequest("/api/v1/core/projects/{id}/resume", "post", {
    pathParams: { id },
  });
}

export function beginClosingProject(id: string) {
  return openapiRequest("/api/v1/core/projects/{id}/begin-closing", "post", {
    pathParams: { id },
  });
}

export function closeProject(
  id: string,
  body: RequestBodyFor<"/api/v1/core/projects/{id}/close", "post">,
) {
  return openapiRequest("/api/v1/core/projects/{id}/close", "post", {
    pathParams: { id },
    body,
  });
}

export function reopenProject(
  id: string,
  body: RequestBodyFor<"/api/v1/core/projects/{id}/reopen", "post">,
) {
  return openapiRequest("/api/v1/core/projects/{id}/reopen", "post", {
    pathParams: { id },
    body,
  });
}

export function cancelProject(id: string) {
  return openapiRequest("/api/v1/core/projects/{id}/cancel", "post", {
    pathParams: { id },
  });
}

export async function getProjectSetup(id: string, signal?: AbortSignal) {
  return openapiRequest("/api/v1/core/projects/{id}/setup", "get", {
    pathParams: { id },
    signal,
  });
}

export async function getProjectSetupSteps(
  id: string,
  signal?: AbortSignal,
): Promise<ApiResponse<ProjectSetupStepItem[]>> {
  return openapiRequest("/api/v1/core/projects/{id}/setup-steps", "get", {
    pathParams: { id },
    signal,
  }) as unknown as Promise<ApiResponse<ProjectSetupStepItem[]>>;
}

export async function getProjectReadiness(
  id: string,
  signal?: AbortSignal,
): Promise<ApiResponse<ProjectReadinessResponse>> {
  return openapiRequest("/api/v1/core/projects/{id}/readiness", "get", {
    pathParams: { id },
    signal,
  }) as unknown as Promise<ApiResponse<ProjectReadinessResponse>>;
}

export async function evaluateProjectReadiness(id: string) {
  return openapiRequest("/api/v1/core/projects/{id}/readiness:evaluate", "post", {
    pathParams: { id },
  });
}

export async function completeSetupStep(id: string, step: string) {
  return openapiRequest("/api/v1/core/projects/{id}/setup/{step}/complete", "post", {
    pathParams: { id, step },
  });
}

export async function reopenSetupStep(id: string, step: string) {
  return openapiRequest("/api/v1/core/projects/{id}/setup/{step}/reopen", "post", {
    pathParams: { id, step },
  });
}

export async function skipSetupStep(
  id: string,
  step: string,
  body: RequestBodyFor<"/api/v1/core/projects/{id}/setup/{step}/skip", "post">,
) {
  return openapiRequest("/api/v1/core/projects/{id}/setup/{step}/skip", "post", {
    pathParams: { id, step },
    body,
  });
}
