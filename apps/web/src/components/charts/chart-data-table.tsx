import * as React from "react";
import { cn } from "@/lib/utils";

export interface ChartDataTableColumn {
  key: string;
  header: string;
  align?: "start" | "end";
}

export interface ChartDataTableRow {
  id: string;
  cells: Record<string, React.ReactNode>;
}

export interface ChartDataTableProps {
  caption: string;
  columns: ChartDataTableColumn[];
  rows: ChartDataTableRow[];
  /** Visually hidden but available to assistive tech (default). */
  srOnly?: boolean;
  className?: string;
}

/** Accessible tabular alternative for any chart (plan UX-006). */
export function ChartDataTable({
  caption,
  columns,
  rows,
  srOnly = true,
  className,
}: ChartDataTableProps) {
  // A table ignores `width: 1px`, so hide it with a wrapper. `sr-only` on the
  // table itself lets its content widen the page and adds a horizontal scrollbar.
  const table = (
    <table className={cn("w-full border-collapse text-start text-caption", className)}>
      <caption className={srOnly ? "sr-only" : "pb-2 text-start text-caption text-muted-foreground"}>
        {caption}
      </caption>
      <thead>
        <tr className="border-b border-border text-muted-foreground">
          {columns.map((col) => (
            <th
              key={col.key}
              scope="col"
              className={cn("px-2 py-1.5 font-medium", col.align === "end" ? "text-end" : "text-start")}
            >
              {col.header}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr key={row.id} className="border-b border-border/60 last:border-0">
            {columns.map((col) => (
              <td
                key={col.key}
                className={cn("px-2 py-1.5", col.align === "end" ? "text-end" : "text-start")}
              >
                {row.cells[col.key]}
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );

  return srOnly ? <div className="sr-only">{table}</div> : table;
}
