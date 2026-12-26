"use client";

import * as React from "react";
import { cn } from "@/lib/utils";

export interface FilterChipItem {
  id: string;
  label: string;
  count?: number;
  tone?: "neutral" | "primary" | "info" | "ok" | "warn" | "danger" | "purple";
}

export interface FilterChipsProps {
  items: FilterChipItem[];
  value: string;
  onChange: (id: string) => void;
  ariaLabel?: string;
  className?: string;
}

const DOT_CLASS: Record<NonNullable<FilterChipItem["tone"]>, string> = {
  neutral: "bg-ink-500",
  primary: "bg-primary",
  info: "bg-info-700",
  ok: "bg-ok-600",
  warn: "bg-warn-700",
  danger: "bg-danger-700",
  purple: "bg-purple-600",
};

export function FilterChips({
  items,
  value,
  onChange,
  ariaLabel,
  className,
}: FilterChipsProps) {
  return (
    <div
      role="group"
      aria-label={ariaLabel}
      className={cn("flex flex-wrap items-center gap-2", className)}
    >
      {items.map((item) => {
        const active = item.id === value;
        return (
          <button
            key={item.id}
            type="button"
            aria-pressed={active}
            onClick={() => onChange(item.id)}
            className={cn(
              "inline-flex items-center gap-1.5 rounded-[4px] border px-2.5 py-1 text-caption font-medium transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary",
              active
                ? "border-ink-900 bg-ink-900 text-white"
                : "border-border bg-card text-foreground hover:bg-hover",
            )}
          >
            {item.tone ? (
              <span
                aria-hidden
                className={cn(
                  "h-1.5 w-1.5 rounded-[1px]",
                  active ? "bg-amber-400" : DOT_CLASS[item.tone],
                )}
              />
            ) : null}
            <span>{item.label}</span>
            {item.count != null ? (
              <span
                className={cn(
                  "num text-[11px]",
                  active ? "text-sand-200" : "text-muted-foreground",
                )}
              >
                {item.count}
              </span>
            ) : null}
          </button>
        );
      })}
    </div>
  );
}
