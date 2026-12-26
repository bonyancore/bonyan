"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Card, Overline } from "@/components/ui/card";
import { ChartDataTable } from "@/components/charts/chart-data-table";
import { cn } from "@/lib/utils";
import { formatDateValue } from "@/lib/format";
import type { Activity, Schedule } from "../api";

interface GanttChartProps {
  schedule: Schedule;
  numerals: string | null;
  onSelectActivity?: (activity: Activity) => void;
}

const DAY_MS = 24 * 60 * 60 * 1000;
const ROW_HEIGHT = 36;
const NAME_COLUMN = 220;
const COLUMN_GAP = 12;
const PLOT_OFFSET = NAME_COLUMN + COLUMN_GAP;

function clampPct(value: number): number {
  return Math.max(0, Math.min(100, value));
}

function parseDay(value: string | null): number | null {
  if (!value) {
    return null;
  }
  const iso = value.slice(0, 10);
  const time = Date.parse(`${iso}T00:00:00Z`);
  return Number.isNaN(time) ? null : time;
}

export function GanttChart({ schedule, numerals, onSelectActivity }: GanttChartProps) {
  const t = useTranslations("schedule");
  const locale = useLocale();

  const timeline = useMemo(() => {
    const starts: number[] = [];
    const finishes: number[] = [];
    const scheduleStart = parseDay(schedule.startDate);
    const scheduleFinish = parseDay(schedule.finishDate);
    if (scheduleStart != null) {
      starts.push(scheduleStart);
    }
    if (scheduleFinish != null) {
      finishes.push(scheduleFinish);
    }

    const rows = schedule.activities.map((activity) => {
      const start = parseDay(activity.earlyStart ?? activity.plannedStart);
      const finish = parseDay(activity.earlyFinish ?? activity.plannedFinish);
      if (start != null) {
        starts.push(start);
      }
      if (finish != null) {
        finishes.push(finish);
      }
      return { activity, start, finish };
    });

    if (starts.length === 0) {
      return null;
    }

    const minStart = Math.min(...starts);
    const rawMaxFinish = finishes.length > 0 ? Math.max(...finishes) : minStart;
    const maxFinish = Math.max(rawMaxFinish, minStart + DAY_MS);
    const totalMs = Math.max(DAY_MS, maxFinish - minStart);
    const midMs = minStart + totalMs / 2;

    const todayMs = parseDay(new Date().toISOString().slice(0, 10));
    const todayPct =
      todayMs != null && todayMs >= minStart && todayMs <= maxFinish
        ? ((todayMs - minStart) / totalMs) * 100
        : null;

    const positionedRows = rows.map((row) => {
      if (row.start == null) {
        return { ...row, startPct: null as number | null, widthPct: 0 };
      }
      const startPct = clampPct(((row.start - minStart) / totalMs) * 100);
      const rawWidthPct =
        ((Math.max(row.finish ?? row.start, row.start) - row.start) / totalMs) * 100;
      return {
        ...row,
        startPct,
        widthPct: Math.max(1.2, Math.min(100 - startPct, rawWidthPct)),
      };
    });

    const codeById = new Map(rows.map(({ activity }) => [activity.id, activity.activityCode]));
    const dependenciesBySuccessor = new Map<string, number>();
    const predecessorsByActivity = new Map<string, string[]>();
    const successorsByActivity = new Map<string, string[]>();
    for (const dep of schedule.dependencies ?? []) {
      dependenciesBySuccessor.set(
        dep.successorActivityId,
        (dependenciesBySuccessor.get(dep.successorActivityId) ?? 0) + 1,
      );
      const predCode = codeById.get(dep.predecessorActivityId) ?? dep.predecessorActivityId.slice(0, 8);
      const succCode = codeById.get(dep.successorActivityId) ?? dep.successorActivityId.slice(0, 8);
      predecessorsByActivity.set(dep.successorActivityId, [
        ...(predecessorsByActivity.get(dep.successorActivityId) ?? []),
        predCode,
      ]);
      successorsByActivity.set(dep.predecessorActivityId, [
        ...(successorsByActivity.get(dep.predecessorActivityId) ?? []),
        succCode,
      ]);
    }

    return {
      minStart,
      midMs,
      maxFinish,
      totalMs,
      todayPct,
      rows: positionedRows,
      dependenciesBySuccessor,
      predecessorsByActivity,
      successorsByActivity,
    };
  }, [schedule]);

  const plotRef = useRef<HTMLDivElement>(null);
  const [plotWidth, setPlotWidth] = useState(0);
  const rawArrowId = useId();
  const arrowId = `gantt-arrow-${rawArrowId.replace(/[^a-zA-Z0-9_-]/g, "")}`;

  useEffect(() => {
    const element = plotRef.current;
    if (!element) {
      return;
    }
    const measure = () => setPlotWidth(element.getBoundingClientRect().width);
    measure();
    if (typeof ResizeObserver === "undefined") {
      return;
    }
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, [timeline]);

  // Links are drawn only when both activities have dates, so every line is grounded
  // in the calculated schedule geometry. Anchor points follow the dependency type.
  const connectors = useMemo(() => {
    if (!timeline || plotWidth <= 0) {
      return [];
    }
    const rtl = locale === "ar";
    const indexById = new Map<string, number>();
    timeline.rows.forEach((row, index) => indexById.set(row.activity.id, index));
    const xOf = (pct: number) =>
      rtl ? plotWidth - (pct / 100) * plotWidth : (pct / 100) * plotWidth;

    const links: { id: string; d: string; title: string }[] = [];
    for (const dependency of schedule.dependencies ?? []) {
      const predecessorIndex = indexById.get(dependency.predecessorActivityId);
      const successorIndex = indexById.get(dependency.successorActivityId);
      if (
        predecessorIndex == null ||
        successorIndex == null ||
        predecessorIndex === successorIndex
      ) {
        continue;
      }
      const predecessor = timeline.rows[predecessorIndex];
      const successor = timeline.rows[successorIndex];
      const predecessorStart = predecessor.startPct;
      const successorStart = successor.startPct;
      if (predecessorStart == null || successorStart == null) {
        continue;
      }

      const type = (dependency.type || "fs").toLowerCase();
      const predecessorPct =
        type === "ss" || type === "sf"
          ? predecessorStart
          : predecessorStart + predecessor.widthPct;
      const successorPct =
        type === "ff" || type === "sf" ? successorStart + successor.widthPct : successorStart;

      const y1 = predecessorIndex * ROW_HEIGHT + ROW_HEIGHT / 2;
      const y2 = successorIndex * ROW_HEIGHT + ROW_HEIGHT / 2;
      const x1 = xOf(predecessorPct);
      const x2 = xOf(successorPct);
      const stub = Math.max(2, Math.min(plotWidth - 2, x1 + (rtl ? -8 : 8)));
      const d = y1 === y2 ? `M ${x1} ${y1} H ${x2}` : `M ${x1} ${y1} H ${stub} V ${y2} H ${x2}`;
      const lag = Number(dependency.lagDays);
      const lagLabel = Number.isFinite(lag) && lag !== 0 ? ` ${lag > 0 ? "+" : ""}${lag}d` : "";

      links.push({
        id: dependency.id,
        d,
        title: `${predecessor.activity.activityCode} \u2192 ${
          successor.activity.activityCode
        } \u00b7 ${type.toUpperCase()}${lagLabel}`,
      });
    }

    return links;
  }, [locale, plotWidth, schedule.dependencies, timeline]);

  if (!timeline) {
    return null;
  }

  const formatMs = (ms: number) =>
    formatDateValue(new Date(ms).toISOString().slice(0, 10), { locale, numerals });

  const rowName = (activity: Activity) =>
    (locale === "ar"
      ? activity.nameAr ?? activity.nameEn
      : activity.nameEn ?? activity.nameAr) ?? activity.activityCode;

  return (
    <Card className="space-y-3 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Overline className="mb-0">{t("ganttTitle")}</Overline>
        <div className="flex flex-wrap items-center gap-3 text-caption text-muted-foreground">
          <span className="inline-flex items-center gap-1.5">
            <span className="h-2.5 w-4 rounded-xs bg-primary" aria-hidden />
            {t("ganttRegular")}
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="h-2.5 w-4 rounded-xs bg-destructive" aria-hidden />
            {t("critical")}
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="h-2.5 w-2.5 rotate-45 bg-foreground" aria-hidden />
            {t("typeMilestone")}
          </span>
          {timeline.todayPct != null ? (
            <span className="inline-flex items-center gap-1.5">
              <span className="h-3 w-0.5 bg-warn-700" aria-hidden />
              {t("ganttToday")}
            </span>
          ) : null}
          <span className="inline-flex items-center gap-1.5">
            <svg viewBox="0 0 16 8" className="h-2 w-4 text-muted-foreground" aria-hidden>
              <path d="M0 4 H10" fill="none" stroke="currentColor" strokeWidth="1.25" />
              <path d="M9 1 L15 4 L9 7 Z" fill="currentColor" />
            </svg>
            {t("ganttDependencyLine")}
          </span>
        </div>
      </div>

      <div className="overflow-x-auto">
        <div className="min-w-[640px]">
          <div className="grid grid-cols-[220px_1fr] items-center gap-3 border-b border-border pb-2 text-caption text-muted-foreground">
            <span className="font-medium">{t("activityName")}</span>
            <div ref={plotRef} className="flex items-center justify-between num">
              <span>{formatMs(timeline.minStart)}</span>
              <span>{formatMs(timeline.midMs)}</span>
              <span>{formatMs(timeline.maxFinish)}</span>
            </div>
          </div>

          <div className="relative">
            {connectors.length > 0 && plotWidth > 0 ? (
              <svg
                aria-hidden
                className="pointer-events-none absolute top-0 z-20 text-muted-foreground/70"
                style={{
                  insetInlineStart: PLOT_OFFSET,
                  width: plotWidth,
                  height: timeline.rows.length * ROW_HEIGHT,
                }}
                viewBox={`0 0 ${plotWidth} ${timeline.rows.length * ROW_HEIGHT}`}
              >
                <defs>
                  <marker
                    id={arrowId}
                    viewBox="0 0 6 6"
                    refX="6"
                    refY="3"
                    markerWidth="6"
                    markerHeight="6"
                    orient="auto"
                  >
                    <path d="M0,0 L6,3 L0,6 Z" fill="currentColor" />
                  </marker>
                </defs>
                {connectors.map((link) => (
                  <path
                    key={link.id}
                    d={link.d}
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={1.25}
                    markerEnd={`url(#${arrowId})`}
                  >
                    <title>{link.title}</title>
                  </path>
                ))}
              </svg>
            ) : null}

            <div>
            {timeline.rows.map(({ activity, start, finish, startPct, widthPct }) => {
              const name = rowName(activity);
              const effectiveStart = start ?? timeline.minStart;
              const effectiveFinish = finish ?? effectiveStart;
              const isMilestone = activity.type === "milestone";
              const depCount = timeline.dependenciesBySuccessor.get(activity.id) ?? 0;
              const tooltip = `${activity.activityCode} · ${name} (${activity.durationDays}d)${
                start != null ? ` · ${formatMs(effectiveStart)}` : ""
              }${finish != null ? ` → ${formatMs(effectiveFinish)}` : ""}${
                depCount > 0 ? ` · ${t("ganttDependencies", { count: depCount })}` : ""
              }`;

              return (
                <div
                  key={activity.id}
                  className="grid grid-cols-[220px_1fr] items-center gap-3 border-b border-border/60 last:border-b-0"
                  style={{ height: ROW_HEIGHT }}
                >
                  <button
                    type="button"
                    disabled={!onSelectActivity}
                    onClick={() => onSelectActivity?.(activity)}
                    className={cn(
                      "flex w-full min-w-0 items-center gap-1.5 text-start text-ui",
                      onSelectActivity
                        ? "cursor-pointer text-foreground hover:text-primary"
                        : "cursor-default text-foreground",
                    )}
                    title={tooltip}
                  >
                    <span className="num shrink-0 text-caption font-medium text-muted-foreground">
                      {activity.activityCode}
                    </span>
                    <span className="min-w-0 flex-1 truncate">{name}</span>
                    {activity.isCritical ? (
                      <span className="shrink-0 rounded-sm bg-danger-100 px-1 text-micro font-semibold text-danger-900">
                        {t("critical")}
                      </span>
                    ) : null}
                  </button>

                  <div className="relative h-6 rounded-xs bg-muted/40">
                    {timeline.todayPct != null ? (
                      <div
                        className="pointer-events-none absolute inset-y-0 z-10 w-0.5 bg-warn-700"
                        style={{ insetInlineStart: `${timeline.todayPct}%` }}
                        aria-hidden
                      />
                    ) : null}

                    {start != null && startPct != null ? (
                      isMilestone ? (
                        <div
                          className={cn(
                            "absolute top-1/2 h-3 w-3 -translate-y-1/2 rotate-45",
                            activity.isCritical ? "bg-destructive" : "bg-foreground",
                          )}
                          style={{ insetInlineStart: `calc(${startPct}% - 6px)` }}
                          title={tooltip}
                        />
                      ) : (
                        <div
                          className={cn(
                            "absolute top-1/2 h-3.5 -translate-y-1/2 rounded-xs",
                            activity.isCritical ? "bg-destructive" : "bg-primary",
                          )}
                          style={{
                            insetInlineStart: `${startPct}%`,
                            width: `${widthPct}%`,
                          }}
                          title={tooltip}
                        />
                      )
                    ) : (
                      <span className="absolute inset-y-0 start-2 flex items-center text-caption text-muted-foreground">
                        {t("ganttUnscheduled")}
                      </span>
                    )}
                  </div>
                </div>
              );
            })}
            </div>
          </div>
        </div>
      </div>

      <p className="text-caption text-muted-foreground">{t("ganttNote")}</p>

      <details className="text-caption">
        <summary className="cursor-pointer text-primary hover:underline">
          {t("ganttTableToggle")}
        </summary>
        <div className="mt-2 overflow-x-auto">
          <ChartDataTable
            srOnly={false}
            caption={t("ganttTitle")}
            columns={[
              { key: "code", header: t("activityCode") },
              { key: "name", header: t("activityName") },
              { key: "duration", header: t("durationDays"), align: "end" },
              { key: "start", header: t("earlyStart") },
              { key: "finish", header: t("earlyFinish") },
              { key: "critical", header: t("critical") },
              { key: "predecessors", header: t("ganttPredecessors") },
              { key: "successors", header: t("ganttSuccessors") },
            ]}
            rows={timeline.rows.map(({ activity, start, finish }) => ({
              id: activity.id,
              cells: {
                code: activity.activityCode,
                name: rowName(activity),
                duration: activity.durationDays,
                start: start != null ? formatMs(start) : t("ganttUnscheduled"),
                finish: finish != null ? formatMs(finish) : "—",
                critical: activity.isCritical ? t("critical") : "—",
                predecessors:
                  (timeline.predecessorsByActivity.get(activity.id) ?? []).join(", ") || "—",
                successors:
                  (timeline.successorsByActivity.get(activity.id) ?? []).join(", ") || "—",
              },
            }))}
          />
        </div>
      </details>
    </Card>
  );
}
