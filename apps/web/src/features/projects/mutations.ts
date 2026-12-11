import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import type { RequestBodyFor } from "@/lib/api/openapi";
import {
  activateProject,
  beginClosingProject,
  cancelProject,
  closeProject,
  completeSetupStep,
  createProject,
  evaluateProjectReadiness,
  holdProject,
  reopenProject,
  reopenSetupStep,
  resumeProject,
  skipSetupStep,
  startProjectSetup,
  updateProject,
  type CreateProjectBody,
  type UpdateProjectBody,
} from "./api";
import { projectKeys } from "./keys";

export function useCreateProject() {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: (body: CreateProjectBody) => createProject(body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectKeys.lists(tenantId) });
    },
  });
}

export function useUpdateProject(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: ({ body, ifMatch }: { body: UpdateProjectBody; ifMatch: string }) =>
      updateProject(projectId, body, ifMatch),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectKeys.detail(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: projectKeys.lists(tenantId) });
    },
  });
}

export function useProjectLifecycle(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: projectKeys.detail(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.lists(tenantId) });
    qc.invalidateQueries({ queryKey: projectKeys.setup(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.readiness(tenantId, projectId) });
  };

  return {
    startSetup: useMutation({
      mutationFn: () => startProjectSetup(projectId),
      onSuccess: invalidate,
    }),
    activate: useMutation({
      mutationFn: (body: RequestBodyFor<"/api/v1/core/projects/{id}/activate", "post">) =>
        activateProject(projectId, body),
      onSuccess: invalidate,
    }),
    hold: useMutation({
      mutationFn: (body: RequestBodyFor<"/api/v1/core/projects/{id}/hold", "post">) =>
        holdProject(projectId, body),
      onSuccess: invalidate,
    }),
    resume: useMutation({
      mutationFn: () => resumeProject(projectId),
      onSuccess: invalidate,
    }),
    beginClosing: useMutation({
      mutationFn: () => beginClosingProject(projectId),
      onSuccess: invalidate,
    }),
    close: useMutation({
      mutationFn: (body: RequestBodyFor<"/api/v1/core/projects/{id}/close", "post">) =>
        closeProject(projectId, body),
      onSuccess: invalidate,
    }),
    reopen: useMutation({
      mutationFn: (body: RequestBodyFor<"/api/v1/core/projects/{id}/reopen", "post">) =>
        reopenProject(projectId, body),
      onSuccess: invalidate,
    }),
    cancel: useMutation({
      mutationFn: () => cancelProject(projectId),
      onSuccess: invalidate,
    }),
  };
}

export function useEvaluateReadiness(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  return useMutation({
    mutationFn: () => evaluateProjectReadiness(projectId),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: projectKeys.readiness(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: projectKeys.setup(tenantId, projectId) });
    },
  });
}

export function useSetupStepActions(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: projectKeys.setup(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.setupSteps(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.readiness(tenantId, projectId) });
  };

  return {
    complete: useMutation({
      mutationFn: (step: string) => completeSetupStep(projectId, step),
      onSuccess: invalidate,
    }),
    reopen: useMutation({
      mutationFn: (step: string) => reopenSetupStep(projectId, step),
      onSuccess: invalidate,
    }),
    skip: useMutation({
      mutationFn: ({
        step,
        reason,
      }: {
        step: string;
        reason: string;
      }) => skipSetupStep(projectId, step, { reason }),
      onSuccess: invalidate,
    }),
  };
}
