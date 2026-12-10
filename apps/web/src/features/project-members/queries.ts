import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getMyPermissions, listProjectMembers } from "./api";
import { projectMemberKeys } from "./keys";

export function useProjectMembers(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectMemberKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listProjectMembers(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useMyPermissions(projectId?: string) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useQuery({
    queryKey: projectMemberKeys.myPermissions(tenantId, projectId),
    queryFn: ({ signal }) => getMyPermissions(projectId, signal),
    enabled: Boolean(tenantId),
  });
}
