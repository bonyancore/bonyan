import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  getProject,
  getProjectReadiness,
  getProjectSetup,
  getProjectSetupSteps,
  listProjects,
  type ListProjectsParams,
} from "./api";
import { projectKeys } from "./keys";

export function useProjectsList(query?: ListProjectsParams) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectKeys.list(tenantId, query),
    queryFn: ({ signal }) => listProjects(query, signal),
    enabled: Boolean(tenantId),
  });
}

export function useProjectDetails(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectKeys.detail(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getProject(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useProjectSetup(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectKeys.setup(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getProjectSetup(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useProjectSetupSteps(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectKeys.setupSteps(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getProjectSetupSteps(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useProjectReadiness(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectKeys.readiness(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => getProjectReadiness(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}
