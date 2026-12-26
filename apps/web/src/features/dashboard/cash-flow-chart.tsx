"use client";

import { useFormatter, useTranslations } from "next-intl";
import { ChartDataTable } from "@/components/charts/chart-data-table";
import { ChartFrame } from "@/components/charts/chart-frame";
import { LineChart } from "@/components/charts/line-chart";
import { ErrorState } from "@/components/ui/error-state";

export type CashFlowPoint = {
  label: string;
  value: number;
  valueText: string;
  description: string;
};

export interface CashFlowChartProps {
  points: CashFlowPoint[];
  loading?: boolean;
  error?: React.ReactNode;
  onRetry?: () => void;
}

export function CashFlowChart({ points, loading, error, onRetry }: CashFlowChartProps) {
  const t = useTranslations("dashboard.cashFlow");
  const tCommon = useTranslations("common");
  const format = useFormatter();
  const isEmpty = points.length === 0;

  return (
    <ChartFrame
      title={t("title")}
      subtitle={t("unit")}
      legend={[{ label: t("actual"), color: "var(--color-steel-700)" }]}
      loading={loading}
      error={
        error ? (
          <ErrorState
            title={t("errorTitle")}
            description={error}
            onRetry={onRetry}
            retryLabel={tCommon("retry")}
          />
        ) : undefined
      }
      isEmpty={isEmpty}
      empty={<p className="text-caption text-muted-foreground">{t("noData")}</p>}
    >
      <LineChart
        ariaLabel={t("ariaLabel")}
        labels={points.map((p) => p.label)}
        series={[
          {
            key: "closing",
            label: t("actual"),
            color: "var(--color-steel-700)",
            values: points.map((p) => p.value),
          },
        ]}
        formatValue={(v) => format.number(v, "integer")}
        height={240}
      />
      <ChartDataTable
        caption={t("title")}
        columns={[
          { key: "week", header: t("weekColumn") },
          { key: "value", header: t("valueColumn"), align: "end" },
        ]}
        rows={points.map((p) => ({
          id: p.label,
          cells: { week: p.label, value: p.valueText },
        }))}
      />
    </ChartFrame>
  );
}
