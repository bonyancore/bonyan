"use client";

import * as React from "react";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export interface DataTableColumn<T> {
  key: string;
  header: React.ReactNode;
  align?: "start" | "center" | "end";
  numeric?: boolean;
  sortable?: boolean;
  sortKey?: string;
  render: (row: T) => React.ReactNode;
}

export interface DataTableSort {
  key: string;
  direction: "asc" | "desc";
}

export interface DataTableProps<T> {
  columns: DataTableColumn<T>[];
  rows: T[];
  getRowKey: (row: T) => string;
  onRowClick?: (row: T) => void;
  loading?: boolean;
  skeletonCount?: number;
  emptyState?: React.ReactNode;
  caption?: string;
  className?: string;
  density?: "compact" | "comfortable";
  sort?: DataTableSort | null;
  onSort?: (key: string) => void;
  rowActions?: (row: T) => React.ReactNode;
  actionsHeader?: React.ReactNode;
}

const ALIGN_CLASSES: Record<"start" | "center" | "end", string> = {
  start: "text-start",
  center: "text-center",
  end: "text-end",
};

const DENSITY_CLASSES: Record<"compact" | "comfortable", string> = {
  compact: "px-3 py-2",
  comfortable: "px-4 py-3",
};

export function DataTable<T>({
  columns,
  rows,
  getRowKey,
  onRowClick,
  loading = false,
  skeletonCount = 4,
  emptyState,
  caption,
  className,
  density = "comfortable",
  sort,
  onSort,
  rowActions,
  actionsHeader,
}: DataTableProps<T>) {
  const rowRefs = React.useRef<(HTMLTableRowElement | null)[]>([]);
  const cellPad = DENSITY_CLASSES[density];

  if (!loading && rows.length === 0 && emptyState) {
    return <>{emptyState}</>;
  }

  const handleRowKeyDown = (e: React.KeyboardEvent<HTMLTableRowElement>, index: number, row: T) => {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      rowRefs.current[index + 1]?.focus();
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      rowRefs.current[index - 1]?.focus();
    } else if (onRowClick && (e.key === "Enter" || e.key === " ")) {
      e.preventDefault();
      onRowClick(row);
    }
  };

  const allColumns = rowActions
    ? [...columns, { key: "__actions__", header: actionsHeader ?? null, align: "end" as const, render: () => null }]
    : columns;

  return (
    <Card className={cn("overflow-hidden", className)}>
      <div className="max-h-[70vh] overflow-auto">
        <table className="w-full border-collapse text-start text-ui">
          {caption ? <caption className="sr-only">{caption}</caption> : null}
          <thead className="sticky top-0 z-10 border-b-2 border-ink-900 bg-card">
            <tr>
              {allColumns.map((col) => {
                const isActions = col.key === "__actions__";
                const sortable = !isActions && col.sortable;
                const colSortKey = col.sortKey ?? col.key;
                const isActive = sort?.key === colSortKey;
                return (
                  <th
                    key={col.key}
                    scope="col"
                    aria-sort={sortable && isActive ? (sort?.direction === "asc" ? "ascending" : "descending") : sortable ? "none" : undefined}
                    className={cn(
                      cellPad,
                      "text-overline font-semibold text-ink-600",
                      ALIGN_CLASSES[col.align ?? "start"],
                    )}
                  >
                    {sortable && onSort ? (
                      <button
                        type="button"
                        onClick={() => onSort(colSortKey)}
                        className="inline-flex items-center gap-1 hover:text-ink-900"
                      >
                        {col.header}
                        <span aria-hidden className="text-ink-300">
                          {isActive ? (sort?.direction === "asc" ? "↑" : "↓") : "↕"}
                        </span>
                      </button>
                    ) : isActions ? (
                      actionsHeader ?? null
                    ) : (
                      col.header
                    )}
                  </th>
                );
              })}
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {loading
              ? Array.from({ length: skeletonCount }).map((_, idx) => (
                  <tr key={`skeleton-${idx}`}>
                    {allColumns.map((col) => (
                      <td key={col.key} className={cn(cellPad)}>
                        <div className="h-4 w-24 animate-pulse rounded bg-sand-200" />
                      </td>
                    ))}
                  </tr>
                ))
              : rows.map((row, idx) => {
                  const interactive = typeof onRowClick === "function";
                  return (
                    <tr
                      key={getRowKey(row)}
                      ref={(el) => {
                        rowRefs.current[idx] = el;
                      }}
                      tabIndex={interactive ? 0 : undefined}
                      onClick={interactive ? () => onRowClick(row) : undefined}
                      onKeyDown={
                        interactive
                          ? (e) => handleRowKeyDown(e, idx, row)
                          : undefined
                      }
                      className={cn(
                        interactive &&
                          "cursor-pointer transition-colors hover:bg-hover focus-visible:bg-hover focus-visible:outline-none",
                      )}
                    >
                      {columns.map((col) => (
                        <td
                          key={col.key}
                          className={cn(cellPad, ALIGN_CLASSES[col.align ?? "start"])}
                        >
                          {col.numeric ? (
                            <span className="num">{col.render(row)}</span>
                          ) : (
                            col.render(row)
                          )}
                        </td>
                      ))}
                      {rowActions ? (
                        <td className={cn(cellPad, "text-end")}>{rowActions(row)}</td>
                      ) : null}
                    </tr>
                  );
                })}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
