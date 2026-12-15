import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getLedgerSummary, getLedgerUnallocated, listLedgerEntries } from "./api";
import { costLedgerKeys } from "./keys";
import type { LedgerEntryPage, LedgerSummary, LedgerUnallocated } from "./api";

export function useCostLedgerList(params: {
  projectId?: string;
  workPackageId?: string;
  costCodeId?: string;
  measure?: string;
  periodId?: string;
  from?: string;
  to?: string;
  limit?: number;
  cursor?: string;
}) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costLedgerKeys.list(tenantId, params),
    queryFn: async ({ signal }) => {
      const res = await listLedgerEntries(params, signal);
      return (res as { data?: LedgerEntryPage }).data ?? (res as unknown as LedgerEntryPage);
    },
    enabled: Boolean(tenantId && params.projectId),
  });
}

export function useCostLedgerSummary(projectId: string | undefined, periodId?: string) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costLedgerKeys.summary(tenantId, projectId ?? "", periodId),
    queryFn: async ({ signal }) => {
      const res = await getLedgerSummary(projectId!, periodId, signal);
      return (res as { data?: LedgerSummary }).data ?? (res as unknown as LedgerSummary);
    },
    enabled: Boolean(tenantId && projectId),
  });
}

export function useCostLedgerUnallocated(projectId: string | undefined, periodId?: string) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: costLedgerKeys.unallocated(tenantId, projectId ?? "", periodId),
    queryFn: async ({ signal }) => {
      const res = await getLedgerUnallocated(projectId!, periodId, signal);
      return (res as { data?: LedgerUnallocated }).data ?? (res as unknown as LedgerUnallocated);
    },
    enabled: Boolean(tenantId && projectId),
  });
}