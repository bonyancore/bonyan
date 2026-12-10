import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { listCostCodes, listMaterials, listParties, listUnits } from "./api";
import { masterDataKeys } from "./keys";

export function useCostCodes() {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: masterDataKeys.costCodes(tenantId),
    queryFn: ({ signal }) => listCostCodes(undefined, signal),
    enabled: Boolean(tenantId),
  });
}

export function useUnits() {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: masterDataKeys.units(tenantId),
    queryFn: ({ signal }) => listUnits(undefined, signal),
    enabled: Boolean(tenantId),
  });
}

export function useMaterials() {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: masterDataKeys.materials(tenantId),
    queryFn: ({ signal }) => listMaterials(undefined, signal),
    enabled: Boolean(tenantId),
  });
}

export function useParties() {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: masterDataKeys.parties(tenantId),
    queryFn: ({ signal }) => listParties(undefined, signal),
    enabled: Boolean(tenantId),
  });
}
