import type { InfiniteData } from "@tanstack/react-query";
import type { TaskListResponse, TaskSummaryDto } from "./api";
import type { BoardState, ColumnId, Module, Tone } from "./types";

export type TaskStatus = "open" | "in_progress" | "snoozed" | "done" | "cancelled";

export type MoveAction = "start" | "complete" | "snooze" | "resume" | "noop" | "unsupported";

export const COMMENT_EDIT_WINDOW_MS = 15 * 60 * 1000;

const statusByColumn: Record<ColumnId, TaskStatus> = {
  todo: "open",
  doing: "in_progress",
  waiting: "snoozed",
  done: "done",
};

const columnByStatus: Record<string, ColumnId> = {
  open: "todo",
  in_progress: "doing",
  snoozed: "waiting",
  done: "done",
};

export function columnForStatus(status: string): ColumnId | null {
  return columnByStatus[status] ?? null;
}

export function statusForColumn(column: ColumnId): TaskStatus {
  return statusByColumn[column];
}

/** Group backend tasks into the four fixed board columns (cancelled tasks are hidden). */
export function buildBoard(items: readonly TaskSummaryDto[]): BoardState {
  const board: BoardState = { todo: [], doing: [], waiting: [], done: [] };
  for (const task of items) {
    const column = columnForStatus(task.status);
    if (column) {
      board[column].push(task.id);
    }
  }
  return board;
}

export function taskModule(task: TaskSummaryDto): Module {
  const sourceModule = task.source?.module;
  return sourceModule === "procurement" || sourceModule === "money" || sourceModule === "quality" || sourceModule === "site"
    ? sourceModule
    : "site";
}

/** Maps a board drop target to the backend lifecycle action. */
export function moveAction(status: string, toColumn: ColumnId): MoveAction {
  if (status === "cancelled") return "unsupported";
  if (columnForStatus(status) === toColumn) return "noop";
  switch (toColumn) {
    case "doing":
      return status === "open" ? "start" : "unsupported";
    case "waiting":
      return status === "open" || status === "in_progress" ? "snooze" : "unsupported";
    case "done":
      return status === "open" || status === "in_progress" || status === "snoozed"
        ? "complete"
        : "unsupported";
    case "todo":
      // Snoozed tasks can return to todo with the explicit resume action.
      // Done, cancelled and in-progress tasks cannot move back to todo.
      return status === "snoozed" ? "resume" : "unsupported";
  }
}

export function kindTone(kind: string): Tone {
  switch (kind) {
    case "approval":
    case "review":
      return "info";
    case "snag":
      return "danger";
    case "confirm":
      return "warn";
    case "action":
      return "primary";
    default:
      return "neutral";
  }
}

export function priorityTone(priority: string): Tone {
  switch (priority) {
    case "urgent":
      return "danger";
    case "high":
      return "warn";
    default:
      return "neutral";
  }
}

export function userDisplayName(
  user: { fullNameEn: string | null; fullNameAr: string | null; email: string | null } | null | undefined,
  locale: string,
): string {
  if (!user) return "";
  const name =
    locale === "ar"
      ? user.fullNameAr ?? user.fullNameEn
      : user.fullNameEn ?? user.fullNameAr;
  return name ?? user.email ?? "";
}

export function initialOf(name: string): string {
  const trimmed = name.trim();
  return trimmed ? trimmed.charAt(0).toUpperCase() : "?";
}

/** Compare an ISO date (yyyy-MM-dd) against a local yyyy-MM-dd day string. */
export function dueTone(dueDate: string | null | undefined, today: string): Tone {
  if (!dueDate) return "neutral";
  const day = dueDate.slice(0, 10);
  if (day === today) return "danger";
  if (day < today) return "danger";
  return "neutral";
}

export function canEditComment(
  createdAt: string,
  now: number,
  isAuthor: boolean,
  isModerator: boolean,
): boolean {
  if (isModerator) return true;
  if (!isAuthor) return false;
  const created = Date.parse(createdAt);
  if (Number.isNaN(created)) return false;
  return now - created <= COMMENT_EDIT_WINDOW_MS;
}

export function localDayString(date = new Date()): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

/** Default snooze time: tomorrow at 09:00 local time, formatted for datetime-local inputs. */
export function defaultSnoozeInput(date = new Date()): string {
  const next = new Date(date);
  next.setDate(next.getDate() + 1);
  next.setHours(9, 0, 0, 0);
  const year = next.getFullYear();
  const month = String(next.getMonth() + 1).padStart(2, "0");
  const day = String(next.getDate()).padStart(2, "0");
  const hours = String(next.getHours()).padStart(2, "0");
  const minutes = String(next.getMinutes()).padStart(2, "0");
  return `${year}-${month}-${day}T${hours}:${minutes}`;
}

const SOURCE_ROUTES: Record<string, (id: string) => string> = {
  "procurement.purchase_order": (id) => `/procurement/purchase-orders/${id}`,
  "procurement.purchase_request": (id) => `/procurement/purchase-requests/${id}`,
  "procurement.rfq": (id) => `/procurement/rfqs/${id}`,
  "procurement.goods_receipt": (id) => `/procurement/goods-receipts/${id}`,
  "procurement.return_note": (id) => `/procurement/return-notes/${id}`,
  "procurement.supplier_invoice": (id) => `/procurement/supplier-invoices/${id}`,
  "procurement.payment_batch": (id) => `/procurement/payment-batches/${id}`,
  "contracts.contract": (id) => `/contracts/${id}`,
  "contracts.variation": (id) => `/contracts/variations/${id}`,
  "contracts.payment_application": (id) => `/contracts/payment-applications/${id}`,
  "contracts.guarantee": (id) => `/contracts/guarantees/${id}`,
  "closeout.punch_item": (id) => `/site/closeout/punch-items/${id}`,
  "planning.site_request": (id) => `/site/requests/${id}`,
  "planning.daily_report": () => "/site/daily-reports",
  "docs.document": () => "/documents",
  "cost.budget": () => "/cost/budgets",
  "cash.receivable": () => "/cash/receivables",
  "cash.payable": () => "/cash/payables",
  "reporting.exception": () => "/reporting/exceptions",
};

const APPROVAL_LINK = /^\/system\/approvals\/instances\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Controlled source-link resolver. Only known entity-type routes or canonical approval
 * instance paths are opened; arbitrary backend-supplied links are ignored.
 */
export function resolveSourceHref(source: TaskSummaryDto["source"]): string | null {
  if (!source) return null;
  const type = source.entityType.toLowerCase();
  const build = SOURCE_ROUTES[type];
  if (build) {
    return build(encodeURIComponent(source.entityId));
  }
  if (source.link && APPROVAL_LINK.test(source.link)) {
    return source.link;
  }
  return null;
}

export type TaskListPages = InfiniteData<TaskListResponse, string | null>;

/** Apply an optimistic move across all loaded pages and adjust server counts once. */
export function applyOptimisticMoveToPages(
  data: TaskListPages | undefined,
  taskId: string,
  targetStatus: TaskStatus,
): TaskListPages | undefined {
  if (!data || data.pages.length === 0) return data;
  const item = data.pages.flatMap((page) => page.items).find((entry) => entry.id === taskId);
  if (!item || item.status === targetStatus) return data;
  const fromColumn = columnForStatus(item.status);
  const toColumn = columnForStatus(targetStatus);
  const completedAt = targetStatus === "done" ? new Date().toISOString() : item.completedAt;
  const dueTodayDelta =
    targetStatus === "done" && item.dueDate && item.dueDate.slice(0, 10) === localDayString() ? -1 : 0;
  const pages = data.pages.map((page) => {
    const counts = {
      todo: Number(page.counts.todo),
      doing: Number(page.counts.doing),
      waiting: Number(page.counts.waiting),
      done: Number(page.counts.done),
      total: Number(page.counts.total),
    };
    if (fromColumn) counts[fromColumn] = Math.max(0, counts[fromColumn] - 1);
    if (toColumn) counts[toColumn] += 1;
    counts.total = counts.todo + counts.doing + counts.waiting + counts.done;
    return {
      ...page,
      counts,
      dueToday: Math.max(0, Number(page.dueToday) + dueTodayDelta),
      items: page.items.map((entry) =>
        entry.id === taskId ? { ...entry, status: targetStatus, completedAt } : entry,
      ),
    };
  });
  return { ...data, pages };
}

