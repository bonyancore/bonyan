"use client";

import { useId, useState, type KeyboardEvent } from "react";
import { curveMonotoneX } from "@visx/curve";
import { Group } from "@visx/group";
import { ParentSize } from "@visx/responsive";
import { scaleLinear, scalePoint } from "@visx/scale";
import { LinePath } from "@visx/shape";
import { useDirection } from "@/hooks/use-direction";
import { cn } from "@/lib/utils";

export interface LineChartSeries {
  key: string;
  label: string;
  /** Stroke colour token (CSS value). */
  color: string;
  /** Dashed stroke for planned/baseline/forecast series. */
  dashed?: boolean;
  /** Raw values aligned to the x labels; `null` leaves a gap (never drawn as zero). */
  values: (number | null)[];
}

export interface LineChartProps {
  /** X-axis labels in chronological order. */
  labels: string[];
  series: LineChartSeries[];
  /** Formatter for y-axis ticks and tooltips. */
  formatValue: (value: number) => string;
  /** Format for the accessible keyboard/summary value; defaults to formatValue. */
  ariaLabel: string;
  /** Chart height in px. */
  height?: number;
  /** Highlight a single x index (for example the minimum cash week). */
  highlightIndex?: number | null;
  className?: string;
}

type Size = { width: number; height: number };
type PlotProps = Omit<LineChartProps, "className" | "height"> & Size;

function Plot({
  labels,
  series,
  formatValue,
  ariaLabel,
  highlightIndex,
  width,
  height,
}: PlotProps) {
  const rtl = useDirection() === "rtl";
  const [active, setActive] = useState<number | null>(null);
  const gradientId = useId();

  const margin = { top: 14, bottom: 30, start: 60, end: 16 };
  const left = rtl ? margin.end : margin.start;
  const right = rtl ? margin.start : margin.end;
  const innerW = Math.max(1, width - left - right);
  const innerH = Math.max(1, height - margin.top - margin.bottom);

  const finiteValues: number[] = [];
  for (const s of series) {
    for (const v of s.values) {
      if (v != null && Number.isFinite(v)) finiteValues.push(v);
    }
  }
  if (finiteValues.length === 0 || labels.length === 0) {
    return <div style={{ width, height }} aria-hidden />;
  }

  const rawMin = Math.min(...finiteValues);
  const rawMax = Math.max(...finiteValues);
  const span = rawMax - rawMin || Math.abs(rawMax) || 1;
  const yDomain: [number, number] = [rawMin - span * 0.05, rawMax + span * 0.08];

  const x = scalePoint<string>({
    domain: labels,
    range: rtl ? [innerW, 0] : [0, innerW],
    padding: labels.length > 1 ? 0.4 : 0,
  });
  const y = scaleLinear({
    domain: yDomain,
    range: [innerH, 0],
    nice: true,
  });
  const xPos = (label: string) => x(label) ?? innerW / 2;

  const pointMap = labels.map((label, index) => ({ px: xPos(label), index }));
  const nearest = (offset: number) => {
    let best = 0;
    let bestDist = Infinity;
    for (const p of pointMap) {
      const dist = Math.abs(p.px - offset);
      if (dist < bestDist) {
        bestDist = dist;
        best = p.index;
      }
    }
    return best;
  };

  const onKeyDown = (event: KeyboardEvent<SVGSVGElement>) => {
    if (event.key === "ArrowRight" || event.key === "ArrowLeft") {
      event.preventDefault();
      const forward = event.key === "ArrowRight";
      const step = forward !== rtl ? 1 : -1;
      setActive((current) => {
        const base = current ?? 0;
        return (base + step + labels.length) % labels.length;
      });
    } else if (event.key === "Escape") {
      setActive(null);
    }
  };

  const activeIndex = active;
  const activeLabel = activeIndex != null ? labels[activeIndex] : null;

  return (
    <div className="relative" style={{ width, height }}>
      <svg
        width={width}
        height={height}
        role="img"
        aria-label={ariaLabel}
        tabIndex={0}
        onKeyDown={onKeyDown}
        onFocus={() => setActive((c) => (c == null ? labels.length - 1 : c))}
        onBlur={() => setActive(null)}
        className="rounded-sm outline-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
      >
        <defs>
          {series.map((s) => (
            <linearGradient key={s.key} id={`${gradientId}-${s.key}`} x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor={s.color} stopOpacity={0.14} />
              <stop offset="100%" stopColor={s.color} stopOpacity={0} />
            </linearGradient>
          ))}
        </defs>
        <Group left={left} top={margin.top}>
          {y.ticks(4).map((tick) => (
            <g key={tick} transform={`translate(0,${y(tick)})`}>
              <line
                x2={innerW}
                className={tick === 0 ? "stroke-sand-400" : "stroke-border"}
                strokeDasharray={tick === 0 ? undefined : "3 4"}
              />
              <text
                x={rtl ? innerW + 8 : -8}
                dy="0.32em"
                textAnchor={rtl ? "start" : "end"}
                className="fill-ink-600 text-caption"
              >
                {formatValue(tick)}
              </text>
            </g>
          ))}

          {labels.map((label, index) => {
            const maxLabels = innerW < 420 ? 5 : 9;
            const step = Math.max(1, Math.ceil(labels.length / maxLabels));
            if (index % step !== 0 && index !== labels.length - 1) return null;
            return (
              <text
                key={label}
                x={xPos(label)}
                y={innerH + 20}
                textAnchor="middle"
                className="num fill-ink-700 text-caption"
              >
                {label}
              </text>
            );
          })}

          {highlightIndex != null && labels[highlightIndex] != null ? (
            <rect
              x={xPos(labels[highlightIndex]) - 10}
              y={0}
              width={20}
              height={innerH}
              className="fill-warn-100"
              opacity={0.55}
            />
          ) : null}

          {series.map((s) => {
            const points = s.values
              .map((v, i) => (v == null ? null : { label: labels[i], value: v }))
              .filter((p): p is { label: string; value: number } => p != null);
            if (points.length === 0) return null;
            const last = points[points.length - 1];
            const showArea = !s.dashed && points.length > 1;
            return (
              <g key={s.key}>
                {showArea ? (
                  <path
                    d={`M ${points.map((p) => `${xPos(p.label)},${y(p.value)}`).join(" L ")} L ${xPos(last.label)},${innerH} L ${xPos(points[0].label)},${innerH} Z`}
                    fill={`url(#${gradientId}-${s.key})`}
                    stroke="none"
                  />
                ) : null}
                <LinePath
                  data={points}
                  x={(p) => xPos(p.label)}
                  y={(p) => y(p.value)}
                  curve={curveMonotoneX}
                  fill="none"
                  stroke={s.color}
                  strokeWidth={s.dashed ? 2 : 2.5}
                  strokeDasharray={s.dashed ? "6 4" : undefined}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                />
                <circle
                  cx={xPos(last.label)}
                  cy={y(last.value)}
                  r={4}
                  fill={s.color}
                  className="stroke-card"
                  strokeWidth={2}
                />
              </g>
            );
          })}

          {activeLabel != null ? (
            <g pointerEvents="none">
              <line
                x1={xPos(activeLabel)}
                x2={xPos(activeLabel)}
                y2={innerH}
                className="stroke-ink-300"
                strokeDasharray="3 3"
              />
              {series.map((s) => {
                const v = s.values[activeIndex!];
                if (v == null) return null;
                return (
                  <circle
                    key={s.key}
                    cx={xPos(activeLabel)}
                    cy={y(v)}
                    r={4.5}
                    fill={s.color}
                    className="stroke-card"
                    strokeWidth={2}
                  />
                );
              })}
            </g>
          ) : null}

          <rect
            width={innerW}
            height={innerH}
            fill="transparent"
            onPointerMove={(event) => {
              const offset = event.clientX - event.currentTarget.getBoundingClientRect().left;
              setActive(nearest(offset));
            }}
            onPointerLeave={() => setActive(null)}
          />
        </Group>
      </svg>

      {activeLabel != null ? (
        <div
          className="pointer-events-none absolute z-10 min-w-36 rounded-md bg-ink-950 px-3 py-2 text-caption text-white shadow-hover"
          style={{
            left: left + xPos(activeLabel),
            top: 0,
            transform: "translateX(-50%)",
          }}
        >
          <div className="num mb-1 font-semibold">{activeLabel}</div>
          <dl className="flex flex-col gap-1">
            {series.map((s) => {
              const v = s.values[activeIndex!];
              if (v == null) return null;
              return (
                <div key={s.key} className="flex items-center justify-between gap-4">
                  <dt className="flex items-center gap-1.5 text-ink-300">
                    <span
                      aria-hidden
                      className="inline-block size-2 rounded-[1px]"
                      style={{ backgroundColor: s.color }}
                    />
                    {s.label}
                  </dt>
                  <dd className="num font-semibold">{formatValue(v)}</dd>
                </div>
              );
            })}
          </dl>
        </div>
      ) : null}
    </div>
  );
}

/**
 * Responsive multi-series line chart (plan UX-006).
 * - RTL-safe: time still reads chronologically; the plot flips horizontally.
 * - Keyboard: focus the chart, use Left/Right to inspect each point, Escape to clear.
 * - Null values leave gaps; they are never plotted as zero.
 */
export function LineChart(props: LineChartProps) {
  const { height = 240, className, ...rest } = props;
  return (
    <div className={cn("w-full", className)}>
      <ParentSize>
        {({ width }) =>
          width > 0 ? (
            <Plot {...rest} width={width} height={height} />
          ) : (
            <div style={{ height }} aria-hidden />
          )
        }
      </ParentSize>
    </div>
  );
}
