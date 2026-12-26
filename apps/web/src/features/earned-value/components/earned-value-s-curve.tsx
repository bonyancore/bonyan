"use client";

import { useTranslations } from "next-intl";
import { ChartDataTable } from "@/components/charts/chart-data-table";
import { ChartFrame } from "@/components/charts/chart-frame";
import { LineChart } from "@/components/charts/line-chart";
import { ErrorState } from "@/components/ui/error-state";

export interface SCurveSeriesPoint {
  statusDate: string;
  label: string;
  pv: number | null;
  ev: number | null;
  ac: number | null;
}

export interface EarnedValueSCurveProps {
  points: SCurveSeriesPoint[];
  formatMoney: (value: number) => string;
  formatAxisMoney: (value: number) => string;
  currency: string;
  formulaVersion?: string;
  loading?: boolean;
  error?: React.ReactNode;
  onRetry?: () => void;
}

/**
 * PV/EV/AC S-curve (plan UX-009). Baseline PV is dashed, actual EV/AC solid.
 * Unavailable values stay as gaps, never as zero.
 */
export function EarnedValueSCurveChart({
  points,
  formatMoney,
  formatAxisMoney,
  currency,
  formulaVersion,
  loading,
  error,
  onRetry,
}: EarnedValueSCurveProps) {
  const t = useTranslations("earnedValue");
  const tCommon = useTranslations("common");
  const labels = points.map((p) => p.label);
  const hasAnyValue = points.some((p) => p.pv != null || p.ev != null || p.ac != null);

  const series = [
    {
      key: "pv",
      label: t("pvShort"),
      color: "var(--color-steel-700)",
      dashed: true,
      values: points.map((p) => p.pv),
    },
    {
      key: "ev",
      label: t("evShort"),
      color: "var(--color-ok-600)",
      values: points.map((p) => p.ev),
    },
    {
      key: "ac",
      label: t("acShort"),
      color: "var(--color-warn-700)",
      values: points.map((p) => p.ac),
    },
  ];

  return (
    <ChartFrame
      title={t("sCurveTitle")}
      subtitle={t("sCurveSubtitle", { currency })}
      legend={series.map((s) => ({ label: s.label, color: s.color, dashed: s.dashed }))}
      note={formulaVersion ? t("sCurveFormulaNote", { formulaVersion }) : undefined}
      loading={loading}
      error={
        error ? (
          <ErrorState
            title={t("sCurveErrorTitle")}
            description={error}
            onRetry={onRetry}
            retryLabel={tCommon("retry")}
          />
        ) : undefined
      }
      isEmpty={!hasAnyValue}
      empty={<p className="text-caption text-muted-foreground">{t("noSCurve")}</p>}
    >
      <LineChart
        ariaLabel={t("sCurveAria")}
        labels={labels}
        series={series}
        formatValue={formatAxisMoney}
        height={260}
      />
      <ChartDataTable
        caption={t("sCurveTitle")}
        columns={[
          { key: "date", header: t("statusDate") },
          { key: "pv", header: t("pvShort"), align: "end" },
          { key: "ev", header: t("evShort"), align: "end" },
          { key: "ac", header: t("acShort"), align: "end" },
        ]}
        rows={points.map((p) => ({
          id: p.statusDate,
          cells: {
            date: p.label,
            pv: p.pv == null ? t("unavailable") : formatMoney(p.pv),
            ev: p.ev == null ? t("unavailable") : formatMoney(p.ev),
            ac: p.ac == null ? t("unavailable") : formatMoney(p.ac),
          },
        }))}
      />
    </ChartFrame>
  );
}
