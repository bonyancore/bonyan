"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { ArrowRight } from "lucide-react";
import { Card, Overline } from "@/components/ui/card";
import { Select } from "@/components/ui/field";
import type { EarnedValueSnapshot } from "../api";
import {
  buildSnapshotComparison,
  type SnapshotMetricRow,
} from "../snapshot-comparison";

export interface EarnedValueSnapshotComparisonProps {
  snapshots: EarnedValueSnapshot[];
  dateLabel: (statusDate: string) => string;
  formatMoney: (value: number | null | undefined) => string;
  formatIndex: (value: number | null | undefined) => string;
  formatPercent: (value: number | null | undefined) => string;
  formatNumber: (value: number) => string;
  pointsSuffix: string;
}

export function EarnedValueSnapshotComparison({
  snapshots,
  dateLabel,
  formatMoney,
  formatIndex,
  formatPercent,
  formatNumber,
  pointsSuffix,
}: EarnedValueSnapshotComparisonProps) {
  const t = useTranslations("earnedValue");
  const [fromId, setFromId] = useState<string | null>(null);
  const [toId, setToId] = useState<string | null>(null);

  const fallbackTo = snapshots[0] ?? null;
  const fallbackFrom = snapshots.find((snapshot) => snapshot.id !== fallbackTo?.id) ?? null;
  const to = snapshots.find((snapshot) => snapshot.id === toId) ?? fallbackTo;
  const from =
    snapshots.find((snapshot) => snapshot.id === fromId && snapshot.id !== to?.id) ?? fallbackFrom;

  const header = (
    <div className="flex flex-wrap items-start justify-between gap-2">
      <div>
        <Overline>{t("compareTitle")}</Overline>
        <p className="mt-1 text-caption text-muted-foreground">{t("compareNote")}</p>
      </div>
    </div>
  );

  if (snapshots.length < 2 || !from || !to) {
    return (
      <Card className="space-y-3 p-5">
        {header}
        <p className="text-caption text-muted-foreground">{t("compareNeedsTwo")}</p>
      </Card>
    );
  }

  const rows = buildSnapshotComparison(from, to);

  // A change below the shown precision is not a change. Without this, two equal
  // stored decimals can render as "-0".
  const zeroEpsilon: Record<SnapshotMetricRow["kind"], number> = {
    money: 0.005,
    index: 0.5,
    percent: 0.5,
  };

  const signed = (
    delta: number,
    kind: SnapshotMetricRow["kind"],
    format: (value: number) => string,
  ) => {
    if (Math.abs(delta) < zeroEpsilon[kind]) {
      return t("noChange");
    }
    const sign = delta > 0 ? "+" : "\u2212";
    return `${sign}${format(Math.abs(delta))}`;
  };

  const formatValue = (row: SnapshotMetricRow, value: number | null) => {
    if (value === null) {
      return t("unavailable");
    }
    if (row.kind === "money") {
      return formatMoney(value);
    }
    return row.kind === "index" ? formatIndex(value) : formatPercent(value);
  };

  const formatDelta = (row: SnapshotMetricRow, delta: number | null) => {
    if (delta === null) {
      return t("unavailable");
    }
    if (row.kind === "money") {
      return signed(delta, row.kind, (value) => formatMoney(value));
    }
    if (row.kind === "index") {
      return signed(delta, row.kind, (value) => formatIndex(value));
    }
    return signed(delta, row.kind, (value) =>
      pointsSuffix ? `${formatNumber(value)} ${pointsSuffix}` : formatNumber(value),
    );
  };

  return (
    <Card className="space-y-3 p-5">
      {header}

      <div className="flex flex-wrap items-end gap-3">
        <div>
          <label className="mb-1 block text-caption text-muted-foreground" htmlFor="ev-compare-from">
            {t("compareFrom")}
          </label>
          <Select
            id="ev-compare-from"
            className="h-9 w-56"
            value={from.id}
            onChange={(event) => setFromId(event.target.value)}
          >
            {snapshots
              .filter((snapshot) => snapshot.id !== to.id)
              .map((snapshot) => (
                <option key={snapshot.id} value={snapshot.id}>
                  {dateLabel(snapshot.statusDate)} · v{snapshot.budgetVersion}
                </option>
              ))}
          </Select>
        </div>

        <ArrowRight className="mb-2 h-4 w-4 shrink-0 text-muted-foreground rtl:rotate-180" aria-hidden />

        <div>
          <label className="mb-1 block text-caption text-muted-foreground" htmlFor="ev-compare-to">
            {t("compareTo")}
          </label>
          <Select
            id="ev-compare-to"
            className="h-9 w-56"
            value={to.id}
            onChange={(event) => setToId(event.target.value)}
          >
            {snapshots
              .filter((snapshot) => snapshot.id !== from.id)
              .map((snapshot) => (
                <option key={snapshot.id} value={snapshot.id}>
                  {dateLabel(snapshot.statusDate)} · v{snapshot.budgetVersion}
                </option>
              ))}
          </Select>
        </div>
      </div>

      <div className="overflow-x-auto">
        <table className="w-full min-w-[560px] border-collapse text-start text-ui">
          <caption className="sr-only">
            {t("compareTitle")}: {dateLabel(from.statusDate)} → {dateLabel(to.statusDate)}
          </caption>
          <thead>
            <tr className="border-b border-border text-caption text-muted-foreground">
              <th scope="col" className="px-3 py-2 text-start font-medium">
                {t("compareMetric")}
              </th>
              <th scope="col" className="px-3 py-2 text-start font-medium">
                {dateLabel(from.statusDate)}
              </th>
              <th scope="col" className="px-3 py-2 text-start font-medium">
                {dateLabel(to.statusDate)}
              </th>
              <th scope="col" className="px-3 py-2 text-start font-medium">
                {t("compareChange")}
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => {
              const delta = formatDelta(row, row.delta);
              return (
                <tr key={row.key} className="border-b border-border/60 last:border-0">
                  <th scope="row" className="px-3 py-2 text-start font-normal text-foreground">
                    {t(row.key)}
                  </th>
                  <td className="px-3 py-2 text-muted-foreground"><span className="num">{formatValue(row, row.from)}</span></td>
                  <td className="px-3 py-2 text-foreground"><span className="num">{formatValue(row, row.to)}</span></td>
                  <td className="px-3 py-2 font-medium text-foreground"><span className="num"><span dir="ltr">{delta}</span></span></td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
