"use client";

import * as React from "react";
import { cn } from "@/lib/utils";
import { Chip, type ChipProps } from "@/components/ui/chip";

export interface BoardColumnConfig<TItem> {
  id: string;
  title: string;
  tone?: ChipProps["tone"];
  items: readonly TItem[];
  count?: number;
  emptyText?: string;
}

export interface BoardProps<TItem> {
  columns: readonly BoardColumnConfig<TItem>[];
  renderItem: (item: TItem, columnId: string) => React.ReactNode;
  getItemKey: (item: TItem) => string;
  columnHeaderAction?: (columnId: string) => React.ReactNode;
  className?: string;
  ariaLabel?: string;
}

export function Board<TItem>({
  columns,
  renderItem,
  getItemKey,
  columnHeaderAction,
  className,
  ariaLabel,
}: BoardProps<TItem>) {
  return (
    <div
      role="region"
      aria-label={ariaLabel}
      className={cn(
        "flex gap-4 overflow-x-auto pb-2 lg:grid",
        className,
      )}
      style={{
        gridTemplateColumns: `repeat(${columns.length}, minmax(0, 1fr))`,
      }}
    >
      {columns.map((column) => {
        const total = column.count ?? column.items.length;
        return (
          <section
            key={column.id}
            aria-label={`${column.title} (${total})`}
            className="flex w-72 shrink-0 flex-col gap-2.5 lg:w-auto lg:min-w-0"
          >
            <header className="flex items-center gap-2 border-b-2 border-ink-900 px-1 pb-2">
              <h2 className="truncate text-ui font-semibold text-foreground">{column.title}</h2>
              <Chip tone={column.tone ?? "neutral"} marker={false} className="ms-auto">
                <span className="num">{total}</span>
              </Chip>
              {columnHeaderAction ? columnHeaderAction(column.id) : null}
            </header>
            <div className="flex min-h-24 flex-col gap-2.5">
              {column.items.length === 0 ? (
                column.emptyText ? (
                  <p className="rounded-md border border-dashed border-sand-400 px-3 py-6 text-center text-caption text-ink-600">
                    {column.emptyText}
                  </p>
                ) : null
              ) : (
                column.items.map((item) => (
                  <React.Fragment key={getItemKey(item)}>
                    {renderItem(item, column.id)}
                  </React.Fragment>
                ))
              )}
            </div>
          </section>
        );
      })}
    </div>
  );
}
