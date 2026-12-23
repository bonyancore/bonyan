"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import { getPunchItem } from "./api";
import { closeoutKeys } from "./keys";

export function usePunchItem(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: closeoutKeys.punchItem(tenantId, id ?? ""),
    queryFn: ({ signal }) => getPunchItem(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}
