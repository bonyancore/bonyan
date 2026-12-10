import type { QueryParamsFor } from "@/lib/api/openapi";

export type ListProjectsQuery = QueryParamsFor<"/api/v1/core/projects", "get">;

export const projectKeys = {
  all: (tenantId: string | null | undefined) =>
    ["tenant", tenantId ?? "anonymous", "core", "projects"] as const,
  lists: (tenantId: string | null | undefined) =>
    [...projectKeys.all(tenantId), "list"] as const,
  list: (tenantId: string | null | undefined, query?: ListProjectsQuery) =>
    [...projectKeys.lists(tenantId), query ?? {}] as const,
  details: (tenantId: string | null | undefined) =>
    [...projectKeys.all(tenantId), "detail"] as const,
  detail: (tenantId: string | null | undefined, projectId: string) =>
    [...projectKeys.details(tenantId), projectId] as const,
  setup: (tenantId: string | null | undefined, projectId: string) =>
    [...projectKeys.detail(tenantId, projectId), "setup"] as const,
  setupSteps: (tenantId: string | null | undefined, projectId: string) =>
    [...projectKeys.detail(tenantId, projectId), "setup-steps"] as const,
  readiness: (tenantId: string | null | undefined, projectId: string) =>
    [...projectKeys.detail(tenantId, projectId), "readiness"] as const,
};
