import * as React from "react";
import { cn } from "@/lib/utils";

export interface ProgressProps {
  /** Actual / completed percent (0–100). */
  value: number;
  /** Planned percent (0–100). Rendered as a distinct marker line. */
  planned?: number | null;
  /** Verified percent (0–100). Rendered as a darker overlay on the actual fill. */
  verified?: number | null;
  /** Optional accessible label; defaults to a percentage summary. */
  label?: string;
  /** Semantic colour of the actual fill. */
  tone?: "primary" | "ok" | "info" | "warn" | "danger";
  className?: string;
}

const TONE_FILL: Record<NonNullable<ProgressProps["tone"]>, string> = {
  primary: "bg-primary",
  ok: "bg-ok-600",
  info: "bg-info-700",
  warn: "bg-warn-700",
  danger: "bg-danger-700",
};

const clamp = (n: number | null | undefined) =>
  n == null || Number.isNaN(n) ? null : Math.max(0, Math.min(100, n));

/**
 * Progress bar with optional planned marker and verified fill (plan UX-005).
 * The bar carries a text value for assistive tech; fill is not the only cue
 * because the planned marker is a separate vertical line.
 */
export function Progress({
  value,
  planned,
  verified,
  label,
  tone = "primary",
  className,
}: ProgressProps) {
  const v = clamp(value) ?? 0;
  const p = clamp(planned);
  const ver = clamp(verified);
  return (
    <div
      role="progressbar"
      aria-valuenow={Math.round(v)}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuetext={label ?? `${Math.round(v)}%`}
      className={cn("relative h-2 overflow-hidden rounded-[1px] bg-track", className)}
    >
      <i className={cn("block h-full", TONE_FILL[tone])} style={{ width: `${v}%` }} />
      {ver !== null ? (
        <i
          className="absolute inset-y-0 start-0 bg-ok-800/50"
          style={{ width: `${Math.min(ver, v)}%` }}
          aria-hidden
        />
      ) : null}
      <span
        aria-hidden
        className="absolute inset-0 opacity-90"
        style={{ background: "linear-gradient(to left,#fff 1.5px,transparent 1.5px) 0 0/5% 100%" }}
      />
      {p !== null ? (
        <i
          aria-hidden
          className="absolute -top-0.5 -bottom-0.5 w-0.5 rounded-sm bg-ink-900"
          style={{ insetInlineStart: `calc(${p}% - 1px)` }}
        />
      ) : null}
    </div>
  );
}
