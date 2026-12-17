import * as React from "react";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export interface MatrixColumn<C extends string = string> {
  key: C;
  label: string;
}

export interface MatrixRow<R = unknown, C extends string = string> {
  id: string;
  label: React.ReactNode;
  data: R;
  onClick?: (row: R) => void;
  cells: Record<C, React.ReactNode>;
}

export interface MatrixTableProps<R = unknown, C extends string = string> {
  title?: React.ReactNode;
  columns: MatrixColumn<C>[];
  rows: MatrixRow<R, C>[];
  rowHeaderLabel: string;
  caption?: string;
  className?: string;
}

export function MatrixTable<R, C extends string>({
  title,
  columns,
  rows,
  rowHeaderLabel,
  caption,
  className,
}: MatrixTableProps<R, C>) {
  return (
    <Card className={cn("overflow-hidden", className)}>
      {title ? (
        <div className="px-5 pt-5 pb-2">
          <h2 className="text-h2 text-foreground">{title}</h2>
        </div>
      ) : null}
      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-start text-ui">
          {caption ? <caption className="sr-only">{caption}</caption> : null}
          <thead className="border-b-2 border-ink-900 bg-card">
            <tr>
              <th
                scope="col"
                className="px-3 py-3 text-start text-overline font-semibold text-ink-600 sm:px-5"
              >
                {rowHeaderLabel}
              </th>
              {columns.map((col) => (
                <th
                  key={col.key}
                  scope="col"
                  className="px-2 py-3 text-center text-overline font-semibold text-ink-600 sm:px-4"
                >
                  {col.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {rows.map((row) => {
              const interactive = typeof row.onClick === "function";
              return (
                <tr
                  key={row.id}
                  onClick={interactive ? () => row.onClick?.(row.data) : undefined}
                  onKeyDown={
                    interactive
                      ? (e) => {
                          if (e.key === "Enter" || e.key === " ") {
                            e.preventDefault();
                            row.onClick?.(row.data);
                          }
                        }
                      : undefined
                  }
                  tabIndex={interactive ? 0 : undefined}
                  className={cn(
                    interactive &&
                      "cursor-pointer transition-colors hover:bg-hover focus-visible:bg-hover focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring",
                  )}
                >
                  <th
                    scope="row"
                    className="px-3 py-3.5 text-start font-medium text-foreground sm:px-5"
                  >
                    {row.label}
                  </th>
                  {columns.map((col) => (
                    <td key={col.key} className="px-2 py-3.5 text-center sm:px-4">
                      {row.cells[col.key]}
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
