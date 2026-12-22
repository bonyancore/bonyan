"use client";

import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { listFilesByEntity } from "@/lib/api/files";
import type { FileMetadataDto } from "@/lib/api/files";

export function useFilesByEntity(entityType: string | null, entityId: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  return useQuery<FileMetadataDto[]>({
    queryKey: tenantQueryKey(tenantId, "files-by-entity", entityType ?? "none", entityId ?? "none"),
    queryFn: ({ signal }) => listFilesByEntity(entityType!, entityId!, signal),
    enabled: Boolean(tenantId && entityType && entityId),
    staleTime: 60 * 1000,
  });
}

export type { FileMetadataDto };
