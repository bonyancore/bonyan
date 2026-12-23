"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getProjectDashboard, getProjectKpiTrends, getTradeScorecard, getReportingExceptionSummary, getCompanyPortfolio } from "./api";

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

export function useProjectKpiTrends(projectId: string | undefined, weeks = 8) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "kpi-trends", projectId ?? "", weeks],
    queryFn: ({ signal }) => getProjectKpiTrends(projectId!, weeks, signal),
    enabled: Boolean(tenantId && projectId),
    retry: false,
    staleTime: 5 * 60 * 1000,
  });
}

export function useCompanyPortfolio(params?: Parameters<typeof getCompanyPortfolio>[0]) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: ["tenant", tenantId ?? "anonymous", "reporting", "company-portfolio", params ?? {}],
    queryFn: ({ signal }) => getCompanyPortfolio(params, signal),
    enabled: Boolean(tenantId),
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