import * as React from "react";
import { cn } from "@/lib/utils";

export interface TickBarProps {
  value: number;
  segments?: number;
  tone?: "primary" | "ok" | "info" | "warn" | "danger" | "neutral";
  label?: string;
  className?: string;
}

const TONE_FILL: Record<NonNullable<TickBarProps["tone"]>, string> = {
  primary: "bg-primary",
  ok: "bg-ok-600",
  info: "bg-info-700",
  warn: "bg-warn-700",
  danger: "bg-danger-700",
  neutral: "bg-ink-500",
};

export function TickBar({
  value,
  segments = 20,
  tone = "primary",
  label,
  className,
}: TickBarProps) {
  const clamped = Number.isFinite(value) ? Math.max(0, Math.min(100, value)) : 0;
  const filled = Math.round((clamped / 100) * segments);

  return (
    <div
      role="progressbar"
      aria-valuenow={Math.round(clamped)}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuetext={label ?? `${Math.round(clamped)}%`}
      className={cn("flex items-center gap-[2px]", className)}
    >
      {Array.from({ length: segments }).map((_, idx) => (
        <span
          key={idx}
          aria-hidden
          className={cn(
            "h-2 flex-1 rounded-[1px]",
            idx < filled ? TONE_FILL[tone] : "bg-track",
          )}
        />
      ))}
    </div>
  );
}
