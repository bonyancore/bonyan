"use client";

import type { LandingContent } from "@/content/landing.types";
import {
  BUDGET_K,
  CONNECT_ALERT_DAY,
  PROJECT_DAYS,
  REPORTING_LAG_DAYS,
  TODAY_FOUND_DAY,
  actualConnect,
  actualToday,
  earned,
  planned,
} from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface SCurveProps {
  content: LandingContent["hero"];
}

const xForDay = (d: number) => 44 + d * 6.1;
const yForVal = (v: number) => 236 - (v / BUDGET_K) * 216;

function buildPath(days: number[], fn: (d: number) => number): string {
  return days
    .map(
      (d, i) =>
        `${i === 0 ? "M" : "L"}${xForDay(d).toFixed(1)} ${yForVal(fn(d)).toFixed(1)}`,
    )
    .join("");
}

const PLANNED_DAYS = Array.from({ length: 46 }, (_, i) => i * 2);

export function SCurve({ content }: SCurveProps) {
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);

  const days: number[] = [];
  for (let d = 0; d < day; d += 2) days.push(d);
  days.push(day);

  const lagStart = Math.max(0, day - REPORTING_LAG_DAYS);
  const lagDays = days.filter((d) => d <= lagStart);
  if (day > REPORTING_LAG_DAYS) lagDays.push(lagStart);

  const gapPath =
    day > 0
      ? `${days.map((d, i) => `${i === 0 ? "M" : "L"}${xForDay(d).toFixed(1)} ${yForVal(actualConnect(d, decision)).toFixed(1)}`).join("")}L${[
          ...days,
        ]
          .reverse()
          .map(
            (d) =>
              `${xForDay(d).toFixed(1)} ${yForVal(earned(d)).toFixed(1)}`,
          )
          .join("L")}Z`
      : "";

  const gridValues = [0, 12000, 24000, 36000, 48000];
  const xTicks = [0, 15, 30, 45, 60, 75, 90];

  return (
    <div className="flex flex-col">
      <svg
        viewBox="0 0 600 262"
        role="img"
        aria-label={content.scurveTitle}
        className="block w-full"
        style={{ direction: "ltr" }}
      >
        {gridValues.map((v) => (
          <g key={v}>
            <path
              d={`M44 ${yForVal(v)}H594`}
              fill="none"
              stroke="var(--cc-rule)"
            />
            <text
              x={38}
              y={yForVal(v) + 3}
              textAnchor="end"
              fill="var(--cc-ink-2)"
              fontSize={10}
              fontFamily="var(--font-mono)"
            >
              {v / 1000}
            </text>
          </g>
        ))}

        {xTicks.map((d) => (
          <text
            key={d}
            x={xForDay(d)}
            y={256}
            textAnchor="middle"
            fill="var(--cc-ink-2)"
            fontSize={10}
            fontFamily="var(--font-mono)"
          >
            {d}
          </text>
        ))}

        <path
          d={buildPath(PLANNED_DAYS, planned)}
          fill="none"
          stroke="var(--cc-ink-2)"
          strokeDasharray="4 4"
        />

        {day > 0 && (
          <>
            <path
              d={gapPath}
              fill="var(--cc-signal)"
              opacity={0.3}
            />
            <path
              d={buildPath(days, earned)}
              fill="none"
              stroke="var(--cc-steel)"
              strokeWidth={2}
            />
            <path
              d={buildPath(days, (d) => actualConnect(d, decision))}
              fill="none"
              stroke="var(--cc-signal)"
              strokeWidth={2.5}
            />
            {lagDays.length > 1 && (
              <path
                d={buildPath(lagDays, actualToday)}
                fill="none"
                stroke="var(--cc-crit)"
                strokeWidth={2}
                strokeDasharray="6 3"
              />
            )}
            <rect
              x={xForDay(lagStart)}
              y={214}
              width={(day - lagStart) * 6.1}
              height={20}
              fill="var(--cc-crit)"
              opacity={0.1}
              stroke="var(--cc-crit)"
              strokeDasharray="3 3"
            />
            {day > 25 && (
              <text
                x={xForDay(day - 10.5)}
                y={227}
                textAnchor="middle"
                fill="var(--cc-ink-2)"
                fontSize={10}
                fontFamily="var(--font-mono)"
              >
                {content.notEnteredYet}
              </text>
            )}
          </>
        )}

        {day >= CONNECT_ALERT_DAY && (
          <g>
            <path
              d={`M${xForDay(CONNECT_ALERT_DAY)} 14V236`}
              stroke="var(--cc-steel)"
              strokeWidth={1.5}
              strokeDasharray="2 3"
            />
            <text
              x={xForDay(CONNECT_ALERT_DAY) - 4}
              y={22}
              textAnchor="end"
              fill="var(--cc-steel)"
              fontSize={10}
              fontFamily="var(--font-mono)"
            >
              {content.connectAlert}
            </text>
          </g>
        )}

        {day >= TODAY_FOUND_DAY && (
          <g>
            <path
              d={`M${xForDay(TODAY_FOUND_DAY)} 14V236`}
              stroke="var(--cc-crit)"
              strokeWidth={1.5}
              strokeDasharray="2 3"
            />
            <text
              x={xForDay(TODAY_FOUND_DAY) + 4}
              y={22}
              fill="var(--cc-crit)"
              fontSize={10}
              fontFamily="var(--font-mono)"
            >
              {content.foundLabel}
            </text>
          </g>
        )}

        <path
          d={`M${xForDay(Math.min(PROJECT_DAYS, day))} 10V238`}
          stroke="var(--cc-ink)"
          strokeWidth={1.5}
        />
      </svg>

      <div
        className="flex flex-wrap gap-x-3.5 gap-y-1 px-3.5 py-2 font-mono text-[0.72rem] font-medium text-[var(--cc-ink-2)]"
        style={{ direction: "ltr" }}
      >
        <LegendItem color="var(--cc-ink-2)" label={content.legend.planned} />
        <LegendItem color="var(--cc-steel)" label={content.legend.earned} />
        <LegendItem
          color="var(--cc-signal)"
          label={content.legend.actualConnect}
        />
        <LegendItem
          color="var(--cc-crit)"
          label={content.legend.actualToday}
        />
      </div>
    </div>
  );
}

function LegendItem({ color, label }: { color: string; label: string }) {
  return (
    <span className="inline-flex items-center gap-1.5">
      <span
        aria-hidden
        className="inline-block w-3.5 border-t-[3px]"
        style={{ borderColor: color }}
      />
      {label}
    </span>
  );
}
