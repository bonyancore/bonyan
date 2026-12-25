"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { uploadPlatformFile } from "@/lib/api/files";
import {
  cancelTask,
  completeTask,
  createTask,
  createTaskComment,
  deleteTaskComment,
  editTaskComment,
  reassignTask,
  resumeTask,
  snoozeTask,
  startTask,
  type CreateTaskRequest,
  type TaskCommentDto,
  type TaskSummaryDto,
} from "./api";
import {
  applyOptimisticMoveToPages,
  moveAction,
  statusForColumn,
  type TaskListPages,
} from "./model";
import type { ColumnId } from "./types";

export type MoveTaskVariables = {
  task: TaskSummaryDto;
  toColumn: ColumnId;
  snoozedUntil?: string;
  reason?: string;
};

type ListSnapshot = Array<[readonly unknown[], TaskListPages | undefined]>;

function updateTaskInPages(data: TaskListPages | undefined, updated: TaskSummaryDto) {
  if (!data) return data;
  let found = false;
  const pages = data.pages.map((page) => {
    if (!page.items.some((item) => item.id === updated.id)) return page;
    found = true;
    return {
      ...page,
      items: page.items.map((item) => (item.id === updated.id ? updated : item)),
    };
  });
  return found ? { ...data, pages } : data;
}

export function useCreateTask() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const listPrefix = tenantQueryKey(tenantId, "tasks", "list");

  return useMutation<TaskSummaryDto, unknown, CreateTaskRequest>({
    mutationFn: (body) => createTask(body),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: listPrefix });
    },
  });
}

export function useMoveTask() {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const prefix = tenantQueryKey(tenantId, "tasks");
  const listPrefix = tenantQueryKey(tenantId, "tasks", "list");

  return useMutation<TaskSummaryDto, unknown, MoveTaskVariables, { previous: ListSnapshot }>({
    mutationFn: async (variables) => {
      const { task, toColumn, snoozedUntil, reason } = variables;
      const action = moveAction(task.status, toColumn);
      if (action === "noop") return task;
      if (action === "unsupported") {
        throw new Error("unsupported-transition");
      }
      if (action === "start") {
        return startTask(task.id, task.rowVersion);
      }
      if (action === "complete") {
        return completeTask(task.id, task.rowVersion);
      }
      if (action === "resume") {
        return resumeTask(task.id, task.rowVersion);
      }
      if (!snoozedUntil) {
        throw new Error("snooze-until-required");
      }
      return snoozeTask(task.id, task.rowVersion, snoozedUntil, reason);
    },
    onMutate: async (variables) => {
      await qc.cancelQueries({ queryKey: listPrefix });
      const previous = qc.getQueriesData<TaskListPages>({ queryKey: listPrefix });
      const targetStatus = statusForColumn(variables.toColumn);
      qc.setQueriesData<TaskListPages>({ queryKey: listPrefix }, (old) =>
        old ? applyOptimisticMoveToPages(old, variables.task.id, targetStatus) : old,
      );
      return { previous };
    },
    onError: (_error, _variables, context) => {
      for (const [key, data] of context?.previous ?? []) {
        qc.setQueryData(key, data);
      }
    },
    onSuccess: (updated) => {
      qc.setQueriesData<TaskListPages>({ queryKey: listPrefix }, (old) =>
        updateTaskInPages(old, updated),
      );
    },
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: prefix });
    },
  });
}

export function useReassignTask(taskId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const prefix = tenantQueryKey(tenantId, "tasks");

  return useMutation<TaskSummaryDto, unknown, { rowVersion: number; assigneeId: string }>({
    mutationFn: ({ rowVersion, assigneeId }) => reassignTask(taskId, rowVersion, assigneeId),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: prefix });
    },
  });
}

export function useCancelTask(taskId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const prefix = tenantQueryKey(tenantId, "tasks");

  return useMutation<TaskSummaryDto, unknown, { rowVersion: number; reason?: string }>({
    mutationFn: ({ rowVersion, reason }) => cancelTask(taskId, rowVersion, reason),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: prefix });
    },
  });
}

export function useCreateTaskComment(taskId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const commentsKey = tenantQueryKey(tenantId, "tasks", "comments", taskId);
  const tasksPrefix = tenantQueryKey(tenantId, "tasks");

  return useMutation<
    TaskCommentDto,
    unknown,
    { text: string; mentionedUserIds?: string[] }
  >({
    mutationFn: ({ text, mentionedUserIds }) =>
      createTaskComment(taskId, {
        body: text,
        visibility: "internal",
        mentionedUserIds: mentionedUserIds && mentionedUserIds.length > 0 ? mentionedUserIds : null,
      }),
    onSuccess: (comment) => {
      qc.setQueryData<TaskCommentDto[]>(commentsKey, (old) =>
        old ? [...old, comment] : [comment],
      );
      void qc.invalidateQueries({ queryKey: tasksPrefix });
    },
  });
}

export function useEditTaskComment(taskId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const commentsKey = tenantQueryKey(tenantId, "tasks", "comments", taskId);

  return useMutation<TaskCommentDto, unknown, { commentId: string; body: string }>({
    mutationFn: ({ commentId, body }) => editTaskComment(taskId, commentId, { body }),
    onSuccess: (updated) => {
      qc.setQueryData<TaskCommentDto[]>(commentsKey, (old) =>
        old ? old.map((comment) => (comment.id === updated.id ? updated : comment)) : old,
      );
    },
  });
}

export function useDeleteTaskComment(taskId: string) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const commentsKey = tenantQueryKey(tenantId, "tasks", "comments", taskId);

  return useMutation<void, unknown, string>({
    mutationFn: (commentId) => deleteTaskComment(taskId, commentId),
    onSuccess: (_result, commentId) => {
      qc.setQueryData<TaskCommentDto[]>(commentsKey, (old) =>
        old ? old.filter((comment) => comment.id !== commentId) : old,
      );
    },
  });
}

export function useUploadTaskAttachments(taskId: string, projectId: string | null) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const filesPrefix = tenantQueryKey(tenantId, "files-by-entity");

  return useMutation<void, unknown, File[]>({
    mutationFn: async (files) => {
      for (const file of files) {
        await uploadPlatformFile(file, {
          projectId,
          entityType: "platform.task",
          entityId: taskId,
          category: "task",
        });
      }
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: filesPrefix });
    },
  });
}


