"use client";

import * as React from "react";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export interface DataTableColumn<T> {
  key: string;
  header: React.ReactNode;
  align?: "start" | "center" | "end";
  render: (row: T) => React.ReactNode;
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
}

const ALIGN_CLASSES: Record<"start" | "center" | "end", string> = {
  start: "text-start",
  center: "text-center",
  end: "text-end",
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
}: DataTableProps<T>) {
  const rowRefs = React.useRef<(HTMLTableRowElement | null)[]>([]);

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

  return (
    <Card className={cn("overflow-hidden", className)}>
      <div className="max-h-[70vh] overflow-auto">
        <table className="w-full border-collapse text-start text-ui">
          {caption ? <caption className="sr-only">{caption}</caption> : null}
          <thead className="sticky top-0 z-10 border-b-2 border-ink-900 bg-card/95 backdrop-blur-[2px]">
            <tr>
              {columns.map((col) => (
                <th
                  key={col.key}
                  scope="col"
                  className={cn(
                    "px-4 py-3 text-overline font-semibold text-ink-600",
                    ALIGN_CLASSES[col.align ?? "start"],
                  )}
                >
                  {col.header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {loading
              ? Array.from({ length: skeletonCount }).map((_, idx) => (
                  <tr key={`skeleton-${idx}`}>
                    {columns.map((col) => (
                      <td key={col.key} className="px-4 py-3">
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
                          "cursor-pointer transition-colors hover:bg-hover focus-visible:bg-hover focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring",
                      )}
                    >
                      {columns.map((col) => (
                        <td
                          key={col.key}
                          className={cn("px-4 py-3", ALIGN_CLASSES[col.align ?? "start"])}
                        >
                          {col.render(row)}
                        </td>
                      ))}
                    </tr>
                  );
                })}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
