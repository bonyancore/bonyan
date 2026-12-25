"use client";

import { useFormatter } from "next-intl";
import { Money } from "@/components/i18n/money";
import type { Currency } from "@/i18n/formats";
import { Link } from "@/i18n/navigation";
import { cn } from "@/lib/utils";

export type FinancialMetricTone = "default" | "ok" | "warn" | "danger";

export interface FinancialMetricProps {
  label: string;
  /** `null` or `undefined` renders an explicit unavailable state, never zero. */
  value: number | null | undefined;
  currency?: string;
  kind?: "money" | "number" | "ratio";
  hint?: React.ReactNode;
  href?: string;
  unavailableLabel?: string;
  tone?: FinancialMetricTone;
  className?: string;
}

const TONE_CLASSES: Record<FinancialMetricTone, string> = {
  default: "text-foreground",
  ok: "text-ok-800",
  warn: "text-warn-900",
  danger: "text-danger-900",
};

/**
 * A single ledger measure: label, value, unit, optional hint and source link.
 * Financial values stay LTR and tabular (via `num` / `Money`) inside RTL pages.
 */
export function FinancialMetric({
  label,
  value,
  currency,
  kind = "money",
  hint,
  href,
  unavailableLabel,
  tone = "default",
  className,
}: FinancialMetricProps) {
  const format = useFormatter();
  const display = value ?? null;
  const empty = display === null;

  const body = (
    <div className={cn("flex h-full flex-col gap-1.5 p-4", className)}>
      <p className="text-caption font-medium text-ink-600">{label}</p>
      <p
        className={cn(
          "text-h2 font-semibold",
          empty ? "text-muted-foreground" : TONE_CLASSES[tone],
        )}
      >
        {empty ? (
          <span className="flex flex-wrap items-baseline gap-2">
            <span aria-hidden className="num text-muted-foreground">
              —
            </span>
            <span className="text-caption font-normal text-muted-foreground">
              {unavailableLabel}
            </span>
          </span>
        ) : kind === "money" && currency ? (
          <Money value={display} currency={currency as Currency} compact />
        ) : kind === "ratio" ? (
          <span className="num">
            {format.number(display, "ratio")}
          </span>
        ) : (
          <span className="num">{format.number(display, "integer")}</span>
        )}
      </p>
      {hint ? (
        <p className="mt-auto text-caption text-muted-foreground">{hint}</p>
      ) : null}
    </div>
  );

  if (!href) return body;

  return (
    <Link
      href={href}
      className="group block h-full transition-colors hover:bg-hover focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring"
    >
      {body}
    </Link>
  );
}
