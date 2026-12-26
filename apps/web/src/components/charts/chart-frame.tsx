import * as React from "react";
import { cn } from "@/lib/utils";

export interface ChartLegendItem {
  label: string;
  /** CSS colour or class token used for the mark, e.g. "var(--color-steel-700)". */
  color?: string;
  /** Stroke pattern preview. */
  dashed?: boolean;
  /** Marker shape preview. */
  shape?: "line" | "bar" | "marker";
}

export function ChartLegend({ items, className }: { items: ChartLegendItem[]; className?: string }) {
  if (items.length === 0) return null;
  return (
    <ul
      className={cn("flex flex-wrap items-center gap-x-4 gap-y-1.5 text-caption text-ink-700", className)}
      aria-label="Legend"
    >
      {items.map((item) => (
        <li key={item.label} className="inline-flex items-center gap-1.5">
          {item.shape === "marker" ? (
            <span
              aria-hidden
              className="inline-block size-2.5 rotate-45 rounded-[1px]"
              style={{ backgroundColor: item.color ?? "var(--primary)" }}
            />
          ) : item.shape === "bar" ? (
            <span
              aria-hidden
              className="inline-block h-2.5 w-3.5 rounded-[2px]"
              style={{ backgroundColor: item.color ?? "var(--primary)" }}
            />
          ) : (
            <span
              aria-hidden
              className="inline-block w-4 border-t-2"
              style={{
                borderColor: item.color ?? "var(--primary)",
                borderTopStyle: item.dashed ? "dashed" : "solid",
              }}
            />
          )}
          {item.label}
        </li>
      ))}
    </ul>
  );
}

export interface ChartFrameProps {
  title?: string;
  subtitle?: string;
  actions?: React.ReactNode;
  legend?: ChartLegendItem[];
  /** Source/unit note under the plot. */
  note?: string;
  loading?: boolean;
  error?: React.ReactNode;
  empty?: React.ReactNode;
  isEmpty?: boolean;
  className?: string;
  children: React.ReactNode;
}

/**
 * Shared frame for every chart (plan UX-006): title, period/unit, actions,
 * legend, plot, source note, and explicit loading/empty/error states.
 */
export function ChartFrame({
  title,
  subtitle,
  actions,
  legend,
  note,
  loading,
  error,
  empty,
  isEmpty,
  className,
  children,
}: ChartFrameProps) {
  return (
    <div className={cn("space-y-3", className)}>
      {title || subtitle || actions || legend ? (
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div className="min-w-0">
            {title ? <h3 className="text-ui font-semibold text-foreground">{title}</h3> : null}
            {subtitle ? <p className="text-caption text-muted-foreground">{subtitle}</p> : null}
            {legend && legend.length > 0 ? <ChartLegend items={legend} className="mt-2" /> : null}
          </div>
          {actions ? <div className="flex flex-wrap items-center gap-2">{actions}</div> : null}
        </div>
      ) : null}

      {loading ? (
        <div aria-busy="true" className="h-48 animate-pulse rounded bg-sand-200 sk-shimmer" />
      ) : error ? (
        <div role="alert">{error}</div>
      ) : isEmpty ? (
        <div>{empty}</div>
      ) : (
        children
      )}

      {note ? <p className="text-caption text-muted-foreground">{note}</p> : null}
    </div>
  );
}
