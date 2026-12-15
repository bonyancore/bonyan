"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { updateProjectExceptionRules, type ExceptionRuleOverrideInput } from "./api";
import { useAuth } from "@/features/auth/auth-provider";
import { getProjectDashboard, getTradeScorecard, getReportingExceptionSummary, getReportingException, getTradeScorecardRow, getProjectExceptionRules } from "./api";

export function useProjectDashboard(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "dashboard", projectId ?? ""],
    queryFn: ({ signal }) => getProjectDashboard(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useTradeScorecard(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "trade-scorecard", projectId ?? ""],
    queryFn: ({ signal }) => getTradeScorecard(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useReportingExceptionSummary(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "exception-summary", projectId ?? ""],
    queryFn: ({ signal }) => getReportingExceptionSummary(projectId ? { projectId } : undefined, signal),
    enabled: Boolean(tenantId),
  });
}

export function useReportingException(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "exception", id ?? ""],
    queryFn: ({ signal }) => getReportingException(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useTradeScorecardRow(projectId: string | undefined, workPackageId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "trade-scorecard-row", projectId ?? "", workPackageId ?? ""],
    queryFn: ({ signal }) => getTradeScorecardRow(projectId!, workPackageId!, signal),
    enabled: Boolean(tenantId && projectId && workPackageId),
  });
}

export function useProjectExceptionRules(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "exception-rules", projectId ?? ""],
    queryFn: ({ signal }) => getProjectExceptionRules(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useUpdateProjectExceptionRules(projectId: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (rules: ExceptionRuleOverrideInput[]) => updateProjectExceptionRules(projectId!, rules),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "exception-rules", projectId ?? ""] });
    },
  });
}
