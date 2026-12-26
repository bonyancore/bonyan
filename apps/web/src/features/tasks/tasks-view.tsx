"use client";

import { useDeferredValue, useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuthStore } from "@/features/auth/store";
import { useFilesByEntity } from "@/features/files/queries";
import { useActiveProject } from "@/features/projects/active-project";
import type { ProjectMemberItem } from "@/features/project-members/api";
import { useProjectMembers } from "@/features/project-members/queries";
import type { Locale } from "@/i18n/locales";
import { resolveErrorKey } from "@/lib/api/errors";
import type { TaskSummaryDto } from "./api";
import { Plus } from "lucide-react";
import { Board } from "./board";
import { CalendarView } from "./calendar-view";
import { CreateTaskModal } from "./create-task-modal";
import { kindFrom } from "./files";
import { ListView } from "./list-view";
import { TableView } from "./table-view";
import {
  buildBoard,
  dueTone,
  initialOf,
  kindTone,
  localDayString,
  resolveSourceHref,
  taskModule,
  userDisplayName,
} from "./model";
import {
  useCancelTask,
  useCreateTaskComment,
  useDeleteTaskComment,
  useEditTaskComment,
  useMoveTask,
  useReassignTask,
  useUploadTaskAttachments,
} from "./mutations";
import { useTaskComments, useTaskDetail, useTaskList } from "./queries";
import { Toolbar, type Filter, type View } from "./toolbar";
import type { CardData, ColumnId, TaskDetail } from "./types";

const KNOWN_KINDS = new Set([
  "approval",
  "action",
  "review",
  "snag",
  "follow_up",
  "manual",
  "confirm",
]);

export function TasksView() {
  const t = useTranslations("tasks");
  const tDynamic = t as unknown as (key: string, values?: Record<string, string | number>) => string;
  const nav = useTranslations("nav");
  const tErrors = useTranslations("errors");
  const locale = useLocale() as Locale;

  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const currentUserId = useAuthStore((s) => s.user?.id ?? null);
  const canModerate = useCan(PERMISSIONS.COMMENT_MODERATE);
  const { activeProject, activeProjectId } = useActiveProject();

  const [filter, setFilter] = useState<Filter>("all");
  const [search, setSearch] = useState("");
  const deferredSearch = useDeferredValue(search);
  const [view, setView] = useState<View>("board");
  const [openId, setOpenId] = useState<string>();
  const [createOpen, setCreateOpen] = useState(false);

  const listQuery = useTaskList(
    activeProjectId,
    filter === "all" ? undefined : filter,
    deferredSearch,
  );
  const items = useMemo(
    () => listQuery.data?.pages.flatMap((page) => page.items) ?? [],
    [listQuery.data],
  );
  const counts = listQuery.data?.pages[0]?.counts;
  const today = localDayString();

  const tasksById = useMemo(
    () => Object.fromEntries(items.map((task) => [task.id, task])),
    [items],
  );
  const openIdValue = openId ?? null;
  const detailQuery = useTaskDetail(openIdValue);
  const openTask = (openId ? detailQuery.data : undefined) ?? (openId ? tasksById[openId] : undefined);
  const memberProjectId = openTask?.project?.id ?? activeProjectId ?? undefined;
  const membersQuery = useProjectMembers(memberProjectId);
  const membersRaw = membersQuery.data?.data as
    | ProjectMemberItem[]
    | { items?: ProjectMemberItem[]; members?: ProjectMemberItem[] }
    | undefined;
  const members = useMemo(() => {
    const list = Array.isArray(membersRaw)
      ? membersRaw
      : membersRaw?.items ?? membersRaw?.members ?? [];
    return list
      .filter((member) => member.isActive !== false)
      .map((member) => ({
        id: member.userId,
        name: member.displayName ?? member.email ?? member.userId,
      }));
  }, [membersRaw]);

  const commentsQuery = useTaskComments(openIdValue);
  const filesQuery = useFilesByEntity("platform.task", openIdValue);
  const moveMutation = useMoveTask();
  const commentMutation = useCreateTaskComment(openId ?? "");
  const editCommentMutation = useEditTaskComment(openId ?? "");
  const deleteCommentMutation = useDeleteTaskComment(openId ?? "");
  const reassignMutation = useReassignTask(openId ?? "");
  const cancelMutation = useCancelTask(openId ?? "");
  const attachMutation = useUploadTaskAttachments(openId ?? "", activeProjectId);

  const board = useMemo(() => buildBoard(items), [items]);

  const cards = useMemo(() => {
    const dateFormatter = new Intl.DateTimeFormat(locale, {
      month: "short",
      day: "numeric",
    });
    const result: Record<string, CardData> = {};
    for (const task of items) {
      const kindLabel = KNOWN_KINDS.has(task.kind)
        ? tDynamic(`kinds.${task.kind}`)
        : task.kind;
      const recordNumber = task.titleParams?.recordNumber ?? "";
      const title =
        task.titleCode === "tasks.titles.approval"
          ? tDynamic("titles.approval", { recordNumber })
          : task.titleCode === "tasks.titles.approvalDecided"
            ? tDynamic("titles.approvalDecided", { recordNumber })
            : task.title ?? t("untitled");
      const dueLabel = task.dueDate
        ? task.dueDate.slice(0, 10) === today
          ? t("dueTodayLabel")
          : dateFormatter.format(new Date(`${task.dueDate.slice(0, 10)}T00:00:00`))
        : t("noDue");
      const assigneeName = userDisplayName(task.assignee, locale) || t("unassigned");
      const projectName =
        task.project && task.project.id === activeProject?.id
          ? locale === "ar"
            ? activeProject.nameAr
            : activeProject.nameEn ?? activeProject.nameAr
          : null;
      const meta = projectName ?? task.source?.title ?? undefined;
      result[task.id] = {
        id: task.id,
        code: task.source?.code ?? task.number,
        module: taskModule(task),
        title,
        meta,
        tag: { label: kindLabel, tone: kindTone(task.kind) },
        assignee: { initial: initialOf(assigneeName), name: assigneeName },
        due: { label: dueLabel, tone: dueTone(task.dueDate, today) },
      };
    }
    return result;
  }, [items, locale, t, tDynamic, today, activeProject]);

  const details = useMemo(() => {
    if (!openId || !openTask) return {};
    const sourceHref = resolveSourceHref(openTask.source);
    const whenFormatter = new Intl.DateTimeFormat(locale, {
      dateStyle: "medium",
      timeStyle: "short",
    });
    const detail: TaskDetail = {
      description: openTask.description?.trim() || t("drawer.noDescription"),
      attachments: (filesQuery.data ?? []).map((file) => {
        const name = file.originalName;
        return {
          id: file.id,
          name,
          sizeKb: Math.max(1, Math.round(Number(file.sizeBytes ?? 0) / 1024)),
          kind: kindFrom(name, file.contentType ?? ""),
        };
      }),
      comments: (commentsQuery.data ?? []).map((comment) => ({
        id: comment.id,
        authorId: comment.author.id,
        author: userDisplayName(comment.author, locale) || t("unknownAuthor"),
        text: comment.body,
        when: whenFormatter.format(new Date(comment.createdAt)),
        createdAt: comment.createdAt,
        edited: Boolean(comment.editedAt),
      })),
      source: openTask.source
        ? {
            label: openTask.source.title ?? openTask.source.code ?? t("drawer.source"),
            href: sourceHref,
          }
        : null,
      project: openTask.project
        ? {
            label: [openTask.project.code, locale === "ar" ? openTask.project.nameAr : openTask.project.nameEn]
              .filter(Boolean)
              .join(" · ") || t("drawer.project"),
          }
        : null,
      snoozedUntil: openTask.snoozedUntil,
      commentsLoading: commentsQuery.isLoading,
      attachmentsLoading: filesQuery.isLoading,
    };
    return { [openId]: detail };
  }, [commentsQuery.data, commentsQuery.isLoading, filesQuery.data, filesQuery.isLoading, locale, openId, openTask, t]);

  const dueToday = listQuery.data?.pages[0]?.dueToday ?? 0;

  const moveTask = async (
    task: TaskSummaryDto,
    toColumn: ColumnId,
    snoozedUntil?: string,
  ) => {
    await moveMutation.mutateAsync({ task, toColumn, snoozedUntil });
  };

  const addComment = async (taskId: string, text: string, mentionedUserIds?: string[]) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await commentMutation.mutateAsync({ text, mentionedUserIds });
  };

  const editComment = async (taskId: string, commentId: string, body: string) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await editCommentMutation.mutateAsync({ commentId, body });
  };

  const deleteComment = async (taskId: string, commentId: string) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await deleteCommentMutation.mutateAsync(commentId);
  };

  const reassignTask = async (taskId: string, rowVersion: number, assigneeId: string) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await reassignMutation.mutateAsync({ rowVersion, assigneeId });
  };

  const cancelTask = async (taskId: string, rowVersion: number) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await cancelMutation.mutateAsync({ rowVersion });
    setOpenId(undefined);
  };

  const addAttachments = async (taskId: string, files: File[]) => {
    if (!openId || taskId !== openId) {
      throw new Error("Task is not open");
    }
    await attachMutation.mutateAsync(files);
  };

  return (
    <>
      <PageHeader
        title={nav("tasks")}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Chip tone="primary">{t("dueToday", { count: dueToday })}</Chip>
            {tenantId ? (
              <Button size="sm" onClick={() => setCreateOpen(true)}>
                <Plus className="size-4" aria-hidden />
                {t("create.button")}
              </Button>
            ) : null}
          </div>
        }
      />
      <CreateTaskModal
        open={createOpen}
        onOpenChange={setCreateOpen}
        projectId={activeProjectId ?? null}
        members={members}
      />
      <div className="flex flex-col gap-4">
        <Toolbar
          filter={filter}
          search={search}
          view={view}
          onFilter={setFilter}
          onSearch={setSearch}
          onView={setView}
        />
        {listQuery.isError && (
          <div
            role="alert"
            className="rounded-md border border-danger/30 bg-danger/10 px-4 py-2.5 text-ui text-danger"
          >
            {tErrors(resolveErrorKey(listQuery.error))}
          </div>
        )}
        {listQuery.isLoading ? (
          <div className="grid grid-cols-[repeat(4,minmax(17rem,1fr))] gap-4">
            {[0, 1, 2, 3].map((index) => (
              <div key={index} className="h-48 animate-pulse rounded-lg bg-muted" />
            ))}
          </div>
        ) : !tenantId ? (
          <p className="rounded-md bg-muted px-4 py-6 text-caption text-ink-600">
            {t("signInRequired")}
          </p>
        ) : items.length === 0 ? (
          <p className="rounded-md bg-muted px-4 py-6 text-caption text-ink-600">
            {t("emptyBoard")}
          </p>
        ) : view === "board" ? (
          <Board
            board={board}
            cards={cards}
            counts={counts}
            tasksById={tasksById}
            task={openTask}
            details={details}
            openId={openId}
            locked={filter !== "all"}
            members={members}
            currentUserId={currentUserId}
            canModerate={canModerate}
            onOpen={setOpenId}
            onClose={() => setOpenId(undefined)}
            onMoveTask={moveTask}
            onComment={addComment}
            onEditComment={editComment}
            onDeleteComment={deleteComment}
            onReassign={reassignTask}
            onCancel={cancelTask}
            onAttach={addAttachments}
            onQuickAdd={() => setCreateOpen(true)}
          />
        ) : view === "table" ? (
          <TableView board={board} cards={cards} onOpen={setOpenId} />
        ) : view === "calendar" ? (
          <CalendarView items={items} cards={cards} onOpen={setOpenId} />
        ) : (
          <ListView board={board} counts={counts} cards={cards} onOpen={setOpenId} />
        )}
        {listQuery.hasNextPage && (
          <div className="flex justify-center">
            <Button
              variant="ghost"
              size="sm"
              disabled={listQuery.isFetchingNextPage}
              onClick={() => void listQuery.fetchNextPage()}
            >
              {listQuery.isFetchingNextPage ? t("loadingMore") : t("loadMore")}
            </Button>
          </div>
        )}
      </div>
    </>
  );
}
