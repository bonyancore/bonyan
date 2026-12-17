import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  cancelBudget,
  createBudget,
  createBudgetVersion,
  getBudget,
  listBudgets,
  removeBudgetLine,
  replaceBudgetLines,
  submitBudget,
  type Budget,
  type BudgetLineInput,
} from "./api";
import { budgetKeys } from "./keys";

export function useBudgets(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: budgetKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listBudgets(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useBudget(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: budgetKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getBudget(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

function useApplyBudgetUpdate(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return (updated: Budget) => {
    qc.setQueryData(budgetKeys.detail(tenantId, updated.id), updated);
    qc.invalidateQueries({ queryKey: budgetKeys.list(tenantId, projectId ?? updated.projectId) });
    qc.invalidateQueries({ queryKey: budgetKeys.detail(tenantId, updated.id) });
  };
}

export function useCreateBudget(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: () => createBudget(projectId!),
    onSuccess: apply,
  });
}

export function useCreateBudgetVersion(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, changeReason }: { id: string; changeReason: string }) =>
      createBudgetVersion(id, { projectId: projectId!, changeReason }),
    onSuccess: apply,
  });
}

export function useReplaceBudgetLines(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      lines,
      ifMatch,
    }: {
      id: string;
      lines: BudgetLineInput[];
      ifMatch: string;
    }) => replaceBudgetLines(id, lines, ifMatch),
    onSuccess: apply,
  });
}

export function useRemoveBudgetLine(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      lineId,
      ifMatch,
    }: {
      id: string;
      lineId: string;
      ifMatch: string;
    }) => removeBudgetLine(id, lineId, ifMatch),
    onSuccess: apply,
  });
}

export function useSubmitBudget(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch?: string }) =>
      submitBudget(id, ifMatch),
    onSuccess: apply,
  });
}

export function useCancelBudget(projectId: string | undefined) {
  const apply = useApplyBudgetUpdate(projectId);
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      cancelBudget(id, ifMatch),
    onSuccess: apply,
  });
}
