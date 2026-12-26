"use client";

import { useCallback, useRef, useState } from "react";
import {
  Accessibility,
  type DragEndEvent,
  type DragOverEvent,
  type DragStartEvent,
} from "@dnd-kit/dom";
import { DragDropProvider } from "@dnd-kit/react";
import { move } from "@dnd-kit/helpers";
import * as Dialog from "@radix-ui/react-dialog";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { resolveErrorKey } from "@/lib/api/errors";
import { Column } from "./column";
import { columnOf, sensors } from "./dnd";
import {
  columnForStatus,
  defaultSnoozeInput,
  moveAction,
  type MoveAction,
} from "./model";
import { TaskModal } from "./task-modal";
import type { TaskColumnCounts, TaskSummaryDto } from "./api";
import type { MentionMember } from "./comments-section";
import {
  columnIds,
  type BoardState,
  type CardData,
  type ColumnId,
  type TaskDetail,
} from "./types";

type BoardProps = {
  board: BoardState;
  cards: Record<string, CardData>;
  counts?: TaskColumnCounts;
  tasksById: Record<string, TaskSummaryDto>;
  task?: TaskSummaryDto;
  details: Record<string, TaskDetail>;
  openId: string | undefined;
  locked: boolean;
  members: MentionMember[];
  currentUserId?: string | null;
  canModerate?: boolean;
  onOpen: (id: string) => void;
  onClose: () => void;
  onMoveTask: (task: TaskSummaryDto, toColumn: ColumnId, snoozedUntil?: string) => Promise<void>;
  onComment: (taskId: string, text: string, mentionedUserIds?: string[]) => Promise<void>;
  onEditComment: (taskId: string, commentId: string, body: string) => Promise<void>;
  onDeleteComment: (taskId: string, commentId: string) => Promise<void>;
  onAttach: (taskId: string, files: File[]) => Promise<void>;
  onReassign: (taskId: string, rowVersion: number, assigneeId: string) => Promise<void>;
  onCancel: (taskId: string, rowVersion: number) => Promise<void>;
  onQuickAdd?: () => void;
};

type SnoozePrompt = {
  task: TaskSummaryDto;
  toColumn: ColumnId;
  until: string;
  reason: string;
};

export function Board({
  board,
  cards,
  counts,
  tasksById,
  task,
  details,
  openId,
  locked,
  members,
  currentUserId,
  canModerate,
  onOpen,
  onClose,
  onMoveTask,
  onComment,
  onEditComment,
  onDeleteComment,
  onAttach,
  onReassign,
  onCancel,
  onQuickAdd,
}: BoardProps) {
  const t = useTranslations("tasks");
  const tErrors = useTranslations("errors");
  const [preview, setPreview] = useState<BoardState | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [snooze, setSnooze] = useState<SnoozePrompt | null>(null);
  const snapshot = useRef(board);

  const displayBoard = preview ?? board;

  const runMove = useCallback(
    async (task: TaskSummaryDto, toColumn: ColumnId, snoozedUntil?: string) => {
      setError(null);
      try {
        await onMoveTask(task, toColumn, snoozedUntil);
      } catch (err) {
        setError(tErrors(resolveErrorKey(err)));
      } finally {
        setPreview(null);
      }
    },
    [onMoveTask, tErrors],
  );

  const requestMove = useCallback(
    (id: string, toColumn: ColumnId) => {
      const task = tasksById[id];
      if (!task) return;
      const action = moveAction(task.status, toColumn);
      if (action === "noop") return;
      if (action === "unsupported") {
        setPreview(null);
        setError(t("errors.invalidMove"));
        return;
      }
      if (action === "snooze") {
        setSnooze({
          task,
          toColumn,
          until: defaultSnoozeInput(),
          reason: "",
        });
        return;
      }
      void runMove(task, toColumn);
    },
    [runMove, t, tasksById],
  );

  const title = (source: { data: { title?: string } } | null | undefined) =>
    source?.data.title ?? "";
  const column = (target: Parameters<typeof columnOf>[0]) => {
    const id = columnOf(target);
    return id ? t(`columns.${id}`) : "";
  };

  const handleDragEnd = (event: DragEndEvent) => {
    if (event.canceled) {
      setPreview(snapshot.current === board ? null : board);
      return;
    }
    const id = event.operation.source?.id;
    const task = typeof id === "string" ? tasksById[id] : undefined;
    const target = columnOf(event.operation.target);
    if (!task || !target) {
      setPreview(null);
      return;
    }
    const action: MoveAction = moveAction(task.status, target);
    if (action === "noop" || (task.status === "snoozed" && target === "waiting")) {
      setPreview(board);
      return;
    }
    if (action === "unsupported") {
      setPreview(null);
      setError(t("errors.invalidMove"));
      return;
    }
    if (action === "snooze") {
      setSnooze({
        task,
        toColumn: target,
        until: defaultSnoozeInput(),
        reason: "",
      });
      return;
    }
    void runMove(task, target);
  };

  const openTask = openId ? tasksById[openId] : undefined;
  const openColumn = openTask ? columnForStatus(openTask.status) ?? undefined : undefined;

  return (
    <>
      {error && (
        <div
          role="alert"
          className="rounded-md border border-danger/30 bg-danger/10 px-4 py-2.5 text-ui text-danger"
        >
          {error}
        </div>
      )}
      <DragDropProvider
        sensors={sensors}
        plugins={(defaults) => [
          ...defaults.filter((plugin) => plugin !== Accessibility),
          Accessibility.configure({
            screenReaderInstructions: { draggable: t("a11y.instructions") },
            announcements: {
              dragstart: ({ operation }: DragStartEvent) =>
                t("a11y.start", { title: title(operation.source) }),
              dragover: ({ operation }: DragOverEvent) =>
                t("a11y.over", {
                  title: title(operation.source),
                  column: column(operation.target),
                }),
              dragend: ({ operation, canceled }: DragEndEvent) =>
                canceled
                  ? t("a11y.cancel", { title: title(operation.source) })
                  : t("a11y.drop", {
                      title: title(operation.source),
                      column: column(operation.target),
                    }),
            },
          }),
        ]}
        onDragStart={() => {
          snapshot.current = displayBoard;
        }}
        onDragOver={(event) =>
          setPreview((current) => move(current ?? board, event))
        }
        onDragEnd={handleDragEnd}
      >
        <div
          role="group"
          aria-label={t("board.label")}
          className="grid grid-cols-[repeat(4,minmax(17rem,1fr))] items-start gap-4 overflow-x-auto pb-2"
        >
          {columnIds.map((id, order) => (
            <Column
              key={id}
              id={id}
              ids={displayBoard[id]}
              count={counts ? Number(counts[id]) : undefined}
              cards={cards}
              order={order}
              locked={locked}
              onOpen={onOpen}
              onQuickAdd={onQuickAdd}
            />
          ))}
        </div>
      </DragDropProvider>
      <TaskModal
        card={openId ? cards[openId] : undefined}
        detail={openId ? details[openId] : undefined}
        column={openColumn}
        task={openId ? task : undefined}
        members={members}
        currentUserId={currentUserId}
        canModerate={canModerate}
        onClose={onClose}
        onMove={requestMove}
        onComment={onComment}
        onEditComment={onEditComment}
        onDeleteComment={onDeleteComment}
        onAttach={onAttach}
        onReassign={onReassign}
        onCancel={onCancel}
      />
      <Dialog.Root
        open={!!snooze}
        onOpenChange={(open) => {
          if (!open) {
            setSnooze(null);
            setPreview(null);
          }
        }}
      >
        {snooze && (
          <Dialog.Portal>
            <Dialog.Overlay className="fixed inset-0 z-40 bg-ink-950/40" />
            <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-full max-w-md -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 shadow-hover rtl:translate-x-1/2">
              <Dialog.Title className="text-h2 font-semibold">
                {t("snooze.title")}
              </Dialog.Title>
              <Dialog.Description className="mt-1 text-ui text-ink-700">
                {t("snooze.description")}
              </Dialog.Description>
              <div className="mt-4 flex flex-col gap-3">
                <label className="flex flex-col gap-1 text-ui">
                  <span className="text-ink-700">{t("snooze.until")}</span>
                  <input
                    type="datetime-local"
                    value={snooze.until}
                    onChange={(event) =>
                      setSnooze({ ...snooze, until: event.target.value })
                    }
                    className="h-9 rounded-md bg-muted px-3 text-ui"
                  />
                </label>
                <label className="flex flex-col gap-1 text-ui">
                  <span className="text-ink-700">{t("snooze.reason")}</span>
                  <input
                    type="text"
                    value={snooze.reason}
                    onChange={(event) =>
                      setSnooze({ ...snooze, reason: event.target.value })
                    }
                    className="h-9 rounded-md bg-muted px-3 text-ui"
                  />
                </label>
                <div className="mt-2 flex justify-end gap-2">
                  <Button
                    variant="ghost"
                    size="sm"
                    onClick={() => {
                      setSnooze(null);
                      setPreview(null);
                    }}
                  >
                    {t("snooze.cancel")}
                  </Button>
                  <Button
                    size="sm"
                    disabled={!snooze.until}
                    onClick={() => {
                      const parsed = new Date(snooze.until);
                      if (Number.isNaN(parsed.getTime())) return;
                      const current = snooze;
                      setSnooze(null);
                      void runMove(
                        current.task,
                        current.toColumn,
                        parsed.toISOString(),
                      );
                    }}
                  >
                    {t("snooze.confirm")}
                  </Button>
                </div>
              </div>
            </Dialog.Content>
          </Dialog.Portal>
        )}
      </Dialog.Root>
    </>
  );
}
