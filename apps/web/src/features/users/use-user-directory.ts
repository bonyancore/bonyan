"use client";

import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { listProjectMembers } from "@/features/project-members/api";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";

export interface DirectoryUser {
  id: string;
  email: string | null;
  displayName: string | null;
}

export function shortUserId(id: string): string {
  return id.length > 8 ? `${id.slice(0, 8)}…` : id;
}

export function useUserDirectory() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const status = useAuthStore((s) => s.status);
  const { activeProjectId } = useActiveProject();

  const { data, isLoading } = useQuery({
    queryKey: tenantQueryKey(tenantId, "user-directory", activeProjectId ?? "none"),
    queryFn: ({ signal }) => listProjectMembers(activeProjectId!, signal),
    enabled: status === "authenticated" && Boolean(tenantId) && Boolean(activeProjectId),
    staleTime: 5 * 60 * 1000,
  });

  const users = useMemo<DirectoryUser[]>(() => {
    const raw = data?.data as unknown as
      | { userId: string; email?: string | null; displayName?: string | null }[]
      | { items?: { userId: string; email?: string | null; displayName?: string | null }[] }
      | undefined;
    const items = Array.isArray(raw) ? raw : Array.isArray(raw?.items) ? raw.items : [];
    return items.map((m) => ({
      id: m.userId,
      email: m.email ?? null,
      displayName: m.displayName ?? null,
    }));
  }, [data]);

  const byId = useMemo(() => {
    const map = new Map<string, DirectoryUser>();
    for (const u of users) {
      map.set(u.id, u);
    }
    return map;
  }, [users]);

  const resolveUserName = (id: string): string => {
    const found = byId.get(id);
    if (found) {
      return found.displayName ?? found.email ?? shortUserId(id);
    }
    return shortUserId(id);
  };

  return {
    users,
    isLoading,
    resolveUserName,
  };
}
