import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { ApiResponse } from "@/lib/api/client";
import { useAuth } from "@/features/auth/auth-provider";
import {
  activateWorkPackage,
  applyTemplate,
  archiveWorkPackage,
  completeWorkPackage,
  bulkCreateWorkPackages,
  createWorkPackage,
  getTradeTemplate,
  getWorkPackage,
  holdWorkPackage,
  listAllWorkPackages,
  listTradeTemplates,
  listTrades,
  listWorkPackages,
  reopenWorkPackage,
  resumeWorkPackage,
  setWorkPackageCostCodes,
  unarchiveWorkPackage,
  updateWorkPackage,
  validateWorkPackageCostCode,
  type ApplyTemplateBody,
  type BulkCreateWorkPackagesBody,
  type CreateWorkPackageBody,
  type SetCostCodesBody,
  type TradeTemplateDetail,
  type UpdateWorkPackageBody,
} from "./api";
import { workPackageKeys } from "./keys";

export function useProjectWorkPackages(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: workPackageKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listWorkPackages({ projectId: projectId! } as never, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useAllProjectWorkPackages(projectId: string | undefined, enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: [...workPackageKeys.list(tenantId, projectId ?? ""), "all"] as const,
    queryFn: ({ signal }) => listAllWorkPackages({ projectId: projectId!, limit: 200 }, signal),
    enabled: Boolean(tenantId && projectId && enabled),
  });
}

export function useTrades(enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: workPackageKeys.trades(tenantId),
    queryFn: ({ signal }) => listTrades(signal),
    enabled: Boolean(tenantId && enabled),
  });
}

export function useTradeTemplates(projectType?: string, enabled = true) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "core", "trade-templates", projectType ?? "all"],
    queryFn: ({ signal }) => listTradeTemplates(projectType, signal),
    enabled: Boolean(tenantId && enabled),
  });
}

export function useTradeTemplate(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "core", "trade-template", id ?? ""],
    queryFn: ({ signal }) => getTradeTemplate(id!, signal) as unknown as Promise<ApiResponse<TradeTemplateDetail>>,
    enabled: Boolean(tenantId && id),
  });
}

export function useCreateWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (body: CreateWorkPackageBody) => createWorkPackage(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useBulkCreateWorkPackages(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (body: BulkCreateWorkPackagesBody) => bulkCreateWorkPackages(body),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useApplyTemplate(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: (body: ApplyTemplateBody) => applyTemplate(projectId, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) });
      qc.invalidateQueries({ queryKey: ["tenant", tenantId ?? "anonymous", "core", "projects", projectId] });
    },
  });
}

export function useSetWorkPackageCostCodes(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: SetCostCodesBody }) => setWorkPackageCostCodes(id, body),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useWorkPackage(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: workPackageKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getWorkPackage(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useUpdateWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: UpdateWorkPackageBody; ifMatch: string }) =>
      updateWorkPackage(id, body, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useActivateWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => activateWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useHoldWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, body, ifMatch }: { id: string; body: { reason?: string }; ifMatch: string }) =>
      holdWorkPackage(id, body, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useResumeWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => resumeWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useCompleteWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => completeWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useReopenWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => reopenWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useArchiveWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => archiveWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useUnarchiveWorkPackage(projectId: string) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) => unarchiveWorkPackage(id, ifMatch),
    onSuccess: () => qc.invalidateQueries({ queryKey: workPackageKeys.list(tenantId, projectId) }),
  });
}

export function useValidateWorkPackageCostCode() {
  return useMutation({
    mutationFn: ({ projectId, workPackageId, costCodeId }: { projectId: string; workPackageId: string; costCodeId: string }) =>
      validateWorkPackageCostCode(projectId, workPackageId, costCodeId),
  });
}