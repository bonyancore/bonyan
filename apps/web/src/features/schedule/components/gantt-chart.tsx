"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { cn } from "@/lib/utils";
import { formatDateValue } from "@/lib/format";
import type { Activity, Schedule } from "../api";

interface GanttChartProps {
  schedule: Schedule;
  numerals: string | null;
  onSelectActivity?: (activity: Activity) => void;
}

const DAY_MS = 24 * 60 * 60 * 1000;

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
  const [zoom, setZoom] = useState<"month" | "week">("month");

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
      const baselineStart = parseDay(activity.plannedStart);
      const baselineFinish = parseDay(activity.plannedFinish);
      if (start != null) {
        starts.push(start);
      }
      if (finish != null) {
        finishes.push(finish);
      }
      if (baselineStart != null) {
        starts.push(baselineStart);
      }
      if (baselineFinish != null) {
        finishes.push(baselineFinish);
      }
      return { activity, start, finish, baselineStart, baselineFinish };
    });

    if (starts.length === 0) {
      return null;
    }

    const minStart = Math.min(...starts);
    const rawMaxFinish = finishes.length > 0 ? Math.max(...finishes) : minStart;
    const maxFinish = Math.max(rawMaxFinish, minStart + DAY_MS);
    const totalMs = Math.max(DAY_MS, maxFinish - minStart);
    const totalDays = Math.max(1, Math.ceil(totalMs / DAY_MS));

    const tickCount = zoom === "week" ? Math.min(12, Math.max(3, Math.ceil(totalDays / 7))) : 4;
    const ticks = Array.from({ length: tickCount + 1 }).map((_, idx) =>
      minStart + (totalMs * idx) / tickCount,
    );

    const todayMs = parseDay(new Date().toISOString().slice(0, 10));
    const todayPct =
      todayMs != null && todayMs >= minStart && todayMs <= maxFinish
        ? ((todayMs - minStart) / totalMs) * 100
        : null;

    return {
      minStart,
      maxFinish,
      totalMs,
      ticks,
      todayPct,
      rows,
    };
  }, [schedule, zoom]);

  if (!timeline) {
    return null;
  }

  const formatMs = (ms: number) =>
    formatDateValue(new Date(ms).toISOString().slice(0, 10), { locale, numerals });

  const minWidthClass = zoom === "week" ? "min-w-[920px]" : "min-w-[640px]";

  return (
    <Card className="min-w-0 space-y-3 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Overline>{t("ganttTitle")}</Overline>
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
            <span className="h-2 w-4 rounded-xs bg-sand-300" aria-hidden />
            {t("ganttBaseline")}
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="h-2.5 w-2.5 rotate-45 bg-foreground" aria-hidden />
            {t("typeMilestone")}
          </span>
          <span className="inline-flex items-center gap-1.5">
            <span className="h-3 w-0.5 bg-warn-700" aria-hidden />
            {t("ganttToday")}
          </span>
          <div className="inline-flex items-center gap-1 rounded-[4px] border border-border p-0.5">
            <Button
              size="sm"
              variant={zoom === "month" ? "primary" : "ghost"}
              className="h-6 px-2 text-caption"
              onClick={() => setZoom("month")}
            >
              {t("ganttZoomMonth")}
            </Button>
            <Button
              size="sm"
              variant={zoom === "week" ? "primary" : "ghost"}
              className="h-6 px-2 text-caption"
              onClick={() => setZoom("week")}
            >
              {t("ganttZoomWeek")}
            </Button>
          </div>
        </div>
      </div>

      <div className="overflow-x-auto">
        <div className={minWidthClass}>
          <div className="grid grid-cols-[minmax(180px,240px)_1fr] items-center gap-3 border-b-2 border-ink-900 pb-2 text-caption text-muted-foreground">
            <span className="font-medium">{t("activityName")}</span>
            <div className="flex items-center justify-between">
              {timeline.ticks.map((ms, idx) => (
                <span key={idx} className="num">
                  {formatMs(ms)}
                </span>
              ))}
            </div>
          </div>

          <div className="divide-y divide-border/60">
            {timeline.rows.map(({ activity, start, finish, baselineStart, baselineFinish }) => {
              const name =
                (locale === "ar"
                  ? activity.nameAr ?? activity.nameEn
                  : activity.nameEn ?? activity.nameAr) ?? activity.activityCode;
              const effectiveStart = start ?? timeline.minStart;
              const effectiveFinish = finish ?? effectiveStart;
              const startPct = Math.max(
                0,
                Math.min(100, ((effectiveStart - timeline.minStart) / timeline.totalMs) * 100),
              );
              const rawWidthPct =
                ((Math.max(effectiveFinish, effectiveStart) - effectiveStart) / timeline.totalMs) *
                100;
              const isMilestone = activity.type === "milestone";
              const widthPct = start == null ? 0 : Math.max(1.2, Math.min(100 - startPct, rawWidthPct));

              const hasBaseline = baselineStart != null && baselineFinish != null && !isMilestone;
              const bStartPct = hasBaseline
                ? Math.max(0, Math.min(100, ((baselineStart - timeline.minStart) / timeline.totalMs) * 100))
                : 0;
              const bWidthPct = hasBaseline
                ? Math.max(
                    1.2,
                    Math.min(
                      100 - bStartPct,
                      ((Math.max(baselineFinish, baselineStart) - baselineStart) / timeline.totalMs) * 100,
                    ),
                  )
                : 0;

              const floatPart =
                activity.totalFloatDays != null ? ` · TF ${activity.totalFloatDays}d` : "";
              const tooltip = `${activity.activityCode} · ${name} (${activity.durationDays}d)${floatPart}${
                start != null ? ` · ${formatMs(effectiveStart)}` : ""
              }${finish != null ? ` → ${formatMs(effectiveFinish)}` : ""}`;

              return (
                <div
                  key={activity.id}
                  className="grid grid-cols-[minmax(180px,240px)_1fr] items-center gap-3 py-2"
                >
                  <button
                    type="button"
                    disabled={!onSelectActivity}
                    onClick={() => onSelectActivity?.(activity)}
                    className={cn(
                      "min-w-0 truncate text-start text-ui",
                      onSelectActivity
                        ? "cursor-pointer text-foreground hover:text-primary"
                        : "cursor-default text-foreground",
                    )}
                    title={tooltip}
                  >
                    <span className="num me-1.5 text-caption font-medium text-muted-foreground">
                      {activity.activityCode}
                    </span>
                    <span>{name}</span>
                  </button>

                  <div className="relative h-7 rounded-xs bg-muted/40">
                    {timeline.todayPct != null ? (
                      <div
                        className="pointer-events-none absolute inset-y-0 z-10 w-0.5 bg-warn-700"
                        style={{ insetInlineStart: `${timeline.todayPct}%` }}
                        aria-hidden
                      />
                    ) : null}

                    {hasBaseline ? (
                      <div
                        className="pointer-events-none absolute bottom-1 h-1.5 rounded-xs bg-sand-300"
                        style={{
                          insetInlineStart: `${bStartPct}%`,
                          width: `${bWidthPct}%`,
                        }}
                        aria-hidden
                      />
                    ) : null}

                    {start != null ? (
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
                            "absolute top-1.5 h-3.5 rounded-xs",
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
    </Card>
  );
}
