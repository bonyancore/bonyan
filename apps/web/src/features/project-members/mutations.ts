import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  addProjectMember,
  removeProjectMember,
  updateProjectMember,
  type AddProjectMemberBody,
  type UpdateProjectMemberBody,
} from "./api";
import { projectMemberKeys } from "./keys";

export function useAssignProjectMember(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: AddProjectMemberBody) => addProjectMember(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectMemberKeys.list(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: projectMemberKeys.myPermissions(tenantId, projectId) });
    },
  });
}

export function useUpdateProjectMember(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: ({ userId, body }: { userId: string; body: UpdateProjectMemberBody }) =>
      updateProjectMember(projectId, userId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectMemberKeys.list(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: projectMemberKeys.myPermissions(tenantId, projectId) });
    },
  });
}

export function useRemoveProjectMember(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (userId: string) => removeProjectMember(projectId, userId),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectMemberKeys.list(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: projectMemberKeys.myPermissions(tenantId, projectId) });
    },
  });
}
