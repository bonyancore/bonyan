import * as React from "react";
import { cn } from "@/lib/utils";

export interface BarChartSeries {
  key: string;
  label: string;
  /** CSS colour or token, e.g. "var(--color-steel-700)". */
  color: string;
  values: (number | null)[];
}

export interface BarChartProps {
  ariaLabel: string;
  labels: string[];
  series: BarChartSeries[];
  formatValue: (value: number) => string;
  height?: number;
  className?: string;
}

/**
 * Grouped bar chart for comparable period values (plan UX-006).
 *
 * Bars are decorative; each group carries an accessible summary so screen
 * readers get the values without depending on height or colour.
 */
export function BarChart({
  ariaLabel,
  labels,
  series,
  formatValue,
  height = 200,
  className,
}: BarChartProps) {
  const allValues = series.flatMap((s) =>
    s.values.filter((v): v is number => v != null && Number.isFinite(v)),
  );
  const max = Math.max(1, ...allValues.map((v) => Math.abs(v)));

  return (
    <div className={cn("w-full", className)} role="group" aria-label={ariaLabel}>
      <div className="flex items-end gap-3" style={{ height }}>
        {labels.map((label, index) => {
          const groupSummary = series
            .map((s) => {
              const value = s.values[index];
              return value == null ? `${s.label}: —` : `${s.label}: ${formatValue(value)}`;
            })
            .join(", ");
          return (
            <div key={`${label}-${index}`} className="flex min-w-0 flex-1 flex-col justify-end gap-1">
              <div className="flex flex-1 items-end justify-center gap-1 border-b border-border">
                {series.map((s) => {
                  const value = s.values[index];
                  const safe = value ?? 0;
                  const pct = Math.min(100, (Math.abs(safe) / max) * 100);
                  return (
                    <span
                      key={s.key}
                      aria-hidden
                      className="block w-full max-w-6 rounded-t-[2px]"
                      style={{
                        height: `${Math.max(safe === 0 ? 0 : 2, pct)}%`,
                        backgroundColor: s.color,
                        opacity: value == null ? 0.25 : 1,
                      }}
                    />
                  );
                })}
              </div>
              <span className="truncate text-center text-micro text-muted-foreground">
                {label}
              </span>
              <span className="sr-only">{groupSummary}</span>
            </div>
          );
        })}
      </div>
    </div>
  );
}
