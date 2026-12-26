"use client";

import { useTranslations } from "next-intl";
import { Card, Overline } from "@/components/ui/card";
import { StatusBadge } from "@/components/data-display/status-badge";
import type { SemanticState } from "@/lib/status";

function indexState(value: number | null | undefined): SemanticState {
  if (value == null || !Number.isFinite(value)) return "neutral";
  if (value >= 1) return "completed";
  if (value >= 0.95) return "attention";
  return "blocked";
}

function varianceState(value: number | null | undefined): SemanticState {
  if (value == null || !Number.isFinite(value)) return "neutral";
  if (value >= 0) return "completed";
  return "blocked";
}

export interface EarnedValueInterpretationProps {
  cpi: number | null | undefined;
  spi: number | null | undefined;
  cv: number | null | undefined;
  sv: number | null | undefined;
  formatIndex: (value: number | null | undefined) => string;
  formatMoney: (value: number | null | undefined) => string;
}

/**
 * Plain-language reading of CPI/SPI (plan Phase 2). The index number stays
 * visible; the sentence and status badge carry the meaning.
 */
export function EarnedValueInterpretation({
  cpi,
  spi,
  cv,
  sv,
  formatIndex,
  formatMoney,
}: EarnedValueInterpretationProps) {
  const t = useTranslations("earnedValue");

  const costState = indexState(cpi);
  const scheduleState = indexState(spi);

  const costText =
    cpi == null
      ? t("unavailable")
      : cpi >= 1
        ? t("costAhead", { value: formatMoney(cv) })
        : t("costBehind", { value: formatMoney(cv) });
  const scheduleText =
    spi == null
      ? t("unavailable")
      : spi >= 1
        ? t("scheduleAhead", { value: formatMoney(sv) })
        : t("scheduleBehind", { value: formatMoney(sv) });

  return (
    <Card className="space-y-3 p-5">
      <div>
        <Overline>{t("interpretationTitle")}</Overline>
        <p className="mt-1 text-caption text-muted-foreground">{t("interpretationNote")}</p>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="rounded-md border border-border p-3" data-state={costState}>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span className="text-caption font-medium text-foreground">
              {t("costPerformance")}
            </span>
            <StatusBadge state={costState} label={t("cpi")} />
          </div>
          <div className="num mt-1 text-h2 font-semibold text-foreground">{formatIndex(cpi)}</div>
          <p className="mt-1 text-caption text-muted-foreground">{costText}</p>
          <p className="num mt-1 text-micro text-muted-foreground" data-state={varianceState(cv)}>
            {t("cv")}: {formatMoney(cv)}
          </p>
        </div>
        <div className="rounded-md border border-border p-3" data-state={scheduleState}>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span className="text-caption font-medium text-foreground">
              {t("schedulePerformance")}
            </span>
            <StatusBadge state={scheduleState} label={t("spi")} />
          </div>
          <div className="num mt-1 text-h2 font-semibold text-foreground">{formatIndex(spi)}</div>
          <p className="mt-1 text-caption text-muted-foreground">{scheduleText}</p>
          <p className="num mt-1 text-micro text-muted-foreground" data-state={varianceState(sv)}>
            {t("sv")}: {formatMoney(sv)}
          </p>
        </div>
      </div>
    </Card>
  );
}
