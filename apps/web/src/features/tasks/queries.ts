"use client";

import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import {
  getTask,
  listTaskComments,
  listTasks,
  type TaskCommentDto,
  type TaskSummaryDto,
} from "./api";
import type { Module } from "./types";

export function useTaskList(
  projectId: string | null,
  module: Module | undefined,
  search = "",
) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const trimmedSearch = search.trim();

  return useInfiniteQuery({
    queryKey: tenantQueryKey(tenantId, "tasks", "list", {
      projectId: projectId ?? "all",
      module: module ?? "all",
      search: trimmedSearch || "all",
      limit: 100,
    }),
    queryFn: ({ signal, pageParam }) =>
      listTasks(
        {
          projectId: projectId ?? undefined,
          module,
          search: trimmedSearch || undefined,
          cursor: pageParam ?? undefined,
          limit: 100,
        },
        signal,
      ),
    initialPageParam: null as string | null,
    getNextPageParam: (lastPage) =>
      lastPage.nextCursor ? String(lastPage.nextCursor) : undefined,
    enabled: Boolean(tenantId),
    staleTime: 15 * 1000,
  });
}

export function useTaskDetail(taskId: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  return useQuery<TaskSummaryDto>({
    queryKey: tenantQueryKey(tenantId, "tasks", "detail", taskId ?? "none"),
    queryFn: ({ signal }) => getTask(taskId!, signal),
    enabled: Boolean(tenantId && taskId),
    staleTime: 15 * 1000,
  });
}

export function useTaskComments(taskId: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  return useQuery<TaskCommentDto[]>({
    queryKey: tenantQueryKey(tenantId, "tasks", "comments", taskId ?? "none"),
    queryFn: ({ signal }) => listTaskComments(taskId!, signal),
    enabled: Boolean(tenantId && taskId),
    staleTime: 15 * 1000,
  });
}
