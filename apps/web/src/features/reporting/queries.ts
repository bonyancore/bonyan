"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getProjectDashboard, getTradeScorecard, getReportingExceptionSummary } from "./api";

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




