import { describe, expect, it } from "vitest";
import type { TaskListResponse, TaskSummaryDto } from "./api";
import {
  applyOptimisticMoveToPages,
  buildBoard,
  canEditComment,
  columnForStatus,
  dueTone,
  moveAction,
  resolveSourceHref,
  statusForColumn,
  taskModule,
  userDisplayName,
  type TaskListPages,
} from "./model";

function task(overrides: Partial<TaskSummaryDto> = {}): TaskSummaryDto {
  return {
    id: "task-1",
    number: "TSK-00001",
    kind: "manual",
    title: "Check drawing",
    titleCode: null,
    titleParams: null,
    description: null,
    status: "open",
    priority: "normal",
    dueDate: "2026-12-20",
    snoozedUntil: null,
    snoozeReason: null,
    completedAt: null,
    completedBy: null,
    completionNote: null,
    assignee: { id: "user-1", fullNameEn: "Site Manager", fullNameAr: "مدير الموقع", email: "a@b.c" },
    assignedBy: null,
    project: null,
    source: null,
    rowVersion: 1,
    createdAt: "2026-12-20T08:00:00Z",
    updatedAt: null,
    ...overrides,
  };
}

describe("tasks board model", () => {
  it("maps backend statuses to the four board columns and hides cancelled", () => {
    const board = buildBoard([
      task({ id: "a", status: "open" }),
      task({ id: "b", status: "in_progress" }),
      task({ id: "c", status: "snoozed" }),
      task({ id: "d", status: "done" }),
      task({ id: "e", status: "cancelled" }),
    ]);
    expect(board).toEqual({ todo: ["a"], doing: ["b"], waiting: ["c"], done: ["d"] });
    expect(columnForStatus("cancelled")).toBeNull();
    expect(statusForColumn("waiting")).toBe("snoozed");
  });

  it("maps drops to backend transitions and rejects unsupported moves", () => {
    expect(moveAction("open", "doing")).toBe("start");
    expect(moveAction("open", "waiting")).toBe("snooze");
    expect(moveAction("in_progress", "done")).toBe("complete");
    expect(moveAction("snoozed", "done")).toBe("complete");
    expect(moveAction("open", "todo")).toBe("noop");
    expect(moveAction("in_progress", "todo")).toBe("unsupported");
    expect(moveAction("snoozed", "todo")).toBe("resume");
    expect(moveAction("done", "waiting")).toBe("unsupported");
  });

  it("treats today and overdue due dates as danger", () => {
    expect(dueTone("2026-12-20", "2026-12-20")).toBe("danger");
    expect(dueTone("2026-12-19", "2026-12-20")).toBe("danger");
    expect(dueTone("2026-12-21", "2026-12-20")).toBe("neutral");
    expect(dueTone(null, "2026-12-20")).toBe("neutral");
  });

  it("resolves only known source routes and canonical approval links", () => {
    expect(
      resolveSourceHref({
        module: "procurement",
        entityType: "procurement.purchase_order",
        entityId: "po-1",
        code: "PO-1",
        title: null,
        link: null,
      }),
    ).toBe("/procurement/purchase-orders/po-1");
    const approvalId = "0194a5f0-1111-7000-8000-000000000001";
    expect(
      resolveSourceHref({
        module: "site",
        entityType: "procurement.purchase_order",
        entityId: approvalId,
        code: "PO-1",
        title: null,
        link: `/system/approvals/instances/${approvalId}`,
      }),
    ).toBe(`/procurement/purchase-orders/${approvalId}`);
    expect(
      resolveSourceHref({
        module: "site",
        entityType: "unknown.type",
        entityId: "x",
        code: null,
        title: null,
        link: "https://evil.example/phish",
      }),
    ).toBeNull();
    expect(
      resolveSourceHref({
        module: "procurement",
        entityType: "unknown.type",
        entityId: approvalId,
        code: null,
        title: null,
        link: `/system/approvals/instances/${approvalId}`,
      }),
    ).toBe(`/system/approvals/instances/${approvalId}`);
  });

  it("derives module from the task source and falls back to site", () => {
    expect(taskModule(task())).toBe("site");
    expect(
      taskModule(
        task({
          source: {
            module: "money",
            entityType: "contracts.contract",
            entityId: "c-1",
            code: "C-1",
            title: null,
            link: null,
          },
        }),
      ),
    ).toBe("money");
  });

  it("prefers the locale name and falls back to email", () => {
    expect(userDisplayName({ fullNameEn: "Ali", fullNameAr: "علي", email: "x@y.z" }, "ar")).toBe("علي");
    expect(userDisplayName({ fullNameEn: null, fullNameAr: null, email: "x@y.z" }, "en")).toBe("x@y.z");
    expect(userDisplayName(null, "en")).toBe("");
  });

  it("applies an optimistic move across loaded pages", () => {
    const page: TaskListResponse = {
      items: [task({ id: "a", status: "open" })],
      counts: { todo: 1, doing: 0, waiting: 0, done: 0, total: 1 },
      dueToday: 1,
      nextCursor: "next",
    };
    const data: TaskListPages = { pages: [page], pageParams: [null] };
    const moved = applyOptimisticMoveToPages(data, "a", "in_progress");
    expect(moved?.pages[0]?.items[0]?.status).toBe("in_progress");
    expect(moved?.pages[0]?.counts).toEqual({ todo: 0, doing: 1, waiting: 0, done: 0, total: 1 });
    const missing = applyOptimisticMoveToPages(data, "missing", "in_progress");
    expect(missing).toEqual(data);
  });

  it("allows comment edits inside the 15 minute window or for moderators", () => {
    const created = "2026-12-21T10:00:00Z";
    const now = Date.parse(created);
    expect(canEditComment(created, now + 5 * 60 * 1000, true, false)).toBe(true);
    expect(canEditComment(created, now + 16 * 60 * 1000, true, false)).toBe(false);
    expect(canEditComment(created, now + 60 * 60 * 1000, true, true)).toBe(true);
    expect(canEditComment(created, now, false, false)).toBe(false);
  });
});
