"use client";

import { useTranslations } from "next-intl";
import { BarChart } from "@/components/charts/bar-chart";
import { ChartDataTable } from "@/components/charts/chart-data-table";
import { ChartFrame } from "@/components/charts/chart-frame";
import { LineChart } from "@/components/charts/line-chart";
import { ErrorState } from "@/components/ui/error-state";

export interface CashForecastChartPoint {
  weekNumber: number;
  weekLabel: string;
  openingBalance: number;
  expectedInflows: number;
  expectedOutflows: number;
  closingBalance: number;
  isShortfall: boolean;
}

export interface CashForecastChartProps {
  points: CashForecastChartPoint[];
  currency: string;
  floorAmount: number;
  formatMoney: (value: number) => string;
  formatAxisMoney: (value: number) => string;
  loading?: boolean;
  error?: React.ReactNode;
  onRetry?: () => void;
}

/**
 * Weekly cash forecast visual (plan UX-010): closing balance series, cash-floor
 * threshold line, and the minimum-balance week highlighted. Opening, inflows,
 * outflows and closing stay separate in the accessible table.
 */
export function CashForecastChart({
  points,
  currency,
  floorAmount,
  formatMoney,
  formatAxisMoney,
  loading,
  error,
  onRetry,
}: CashForecastChartProps) {
  const t = useTranslations("cashForecast");
  const tCommon = useTranslations("common");
  const isEmpty = points.length === 0;

  let minIndex = 0;
  points.forEach((p, idx) => {
    if (p.closingBalance < points[minIndex].closingBalance) minIndex = idx;
  });

  const labels = points.map((p) => p.weekLabel);
  const hasFloor = Number.isFinite(floorAmount) && floorAmount > 0;
  const hasShortfall = points.some((p) => p.isShortfall);

  return (
    <ChartFrame
      title={t("chartTitle")}
      subtitle={t("chartSubtitle", { currency })}
      legend={[
        { label: t("closingBalance"), color: "var(--color-steel-700)" },
        ...(hasFloor
          ? [{ label: t("floorAmount"), color: "var(--color-danger-700)", dashed: true }]
          : []),
        ...(hasShortfall
          ? [{ label: t("shortfall"), color: "var(--color-warn-700)", shape: "bar" as const }]
          : []),
      ]}
      note={
        isEmpty
          ? undefined
          : t("chartMinimumNote", {
              week: `W${points[minIndex].weekNumber}`,
              amount: formatMoney(points[minIndex].closingBalance),
            })
      }
      loading={loading}
      error={
        error ? (
          <ErrorState
            title={t("chartErrorTitle")}
            description={error}
            onRetry={onRetry}
            retryLabel={tCommon("retry")}
          />
        ) : undefined
      }
      isEmpty={isEmpty}
      empty={<p className="text-caption text-muted-foreground">{t("noForecast")}</p>}
    >
      <LineChart
        ariaLabel={t("chartAria")}
        labels={labels}
        series={[
          {
            key: "closing",
            label: t("closingBalance"),
            color: "var(--color-steel-700)",
            values: points.map((p) => p.closingBalance),
          },
        ]}
        formatValue={formatAxisMoney}
        highlightIndex={points[minIndex].closingBalance < floorAmount ? minIndex : null}
        height={250}
      />
      <div className="mt-4 border-t border-border pt-3">
        <p className="mb-2 text-caption font-medium text-foreground">{t("flowsChartTitle")}</p>
        <BarChart
          ariaLabel={t("flowsChartAria")}
          labels={labels}
          series={[
            {
              key: "inflows",
              label: t("inflows"),
              color: "var(--color-ok-600)",
              values: points.map((p) => p.expectedInflows),
            },
            {
              key: "outflows",
              label: t("outflows"),
              color: "var(--color-warn-700)",
              values: points.map((p) => p.expectedOutflows),
            },
          ]}
          formatValue={formatAxisMoney}
          height={140}
        />
      </div>
      <ChartDataTable
        caption={t("chartTitle")}
        columns={[
          { key: "week", header: t("week") },
          { key: "opening", header: t("openingBalance"), align: "end" },
          { key: "inflow", header: t("inflows"), align: "end" },
          { key: "outflow", header: t("outflows"), align: "end" },
          { key: "closing", header: t("closingBalance"), align: "end" },
        ]}
        rows={points.map((p) => ({
          id: String(p.weekNumber),
          cells: {
            week: `W${p.weekNumber}`,
            opening: formatMoney(p.openingBalance),
            inflow: formatMoney(p.expectedInflows),
            outflow: formatMoney(p.expectedOutflows),
            closing: formatMoney(p.closingBalance),
          },
        }))}
      />
    </ChartFrame>
  );
}
