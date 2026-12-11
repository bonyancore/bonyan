"use client";

import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { listUsers, type UserListItemDto } from "@/features/users/api";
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
  const { data, isLoading } = useQuery({
    queryKey: tenantQueryKey(tenantId, "user-directory"),
    queryFn: ({ signal }) => listUsers(signal),
    enabled: status === "authenticated" && Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
  });

  const users = useMemo<DirectoryUser[]>(() => {
    const raw = data as unknown as UserListItemDto[] | { items?: UserListItemDto[] } | undefined;
  const items = Array.isArray(raw) ? raw : Array.isArray(raw?.items) ? raw.items : [];
  return items.map((u) => ({
    id: u.id,
    email: u.email ?? null,
    displayName: u.fullNameEn ?? u.fullNameAr ?? null,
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
