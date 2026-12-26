"use client";

import * as React from "react";
import { scaleBand, scaleLinear } from "@visx/scale";
import { Group } from "@visx/group";
import { Bar } from "@visx/shape";
import { ParentSize } from "@visx/responsive";
import { cn } from "@/lib/utils";

export interface BarSeriesDatum {
  id: string;
  label: string;
  value: number;
  negative?: boolean;
  meta?: string;
}

export interface BarSeriesProps {
  data: BarSeriesDatum[];
  height?: number;
  formatValue?: (value: number) => string;
  valueColumnHeader?: string;
  labelColumnHeader?: string;
  ariaLabel?: string;
  onBarClick?: (datum: BarSeriesDatum) => void;
  className?: string;
}

function BarSeriesInner({
  data,
  width,
  height,
  formatValue,
  onBarClick,
}: {
  data: BarSeriesDatum[];
  width: number;
  height: number;
  formatValue: (value: number) => string;
  onBarClick?: (datum: BarSeriesDatum) => void;
}) {
  const [hovered, setHovered] = React.useState<BarSeriesDatum | null>(null);
  const margin = { top: 24, right: 12, bottom: 28, left: 12 };
  const innerWidth = Math.max(0, width - margin.left - margin.right);
  const innerHeight = Math.max(0, height - margin.top - margin.bottom);

  const values = data.map((d) => d.value);
  const minVal = Math.min(0, ...values);
  const maxVal = Math.max(0, ...values);
  const pad = Math.max(1, (maxVal - minVal) * 0.1);

  const xScale = scaleBand<string>({
    domain: data.map((d) => d.id),
    range: [0, innerWidth],
    padding: 0.25,
  });

  const yScale = scaleLinear<number>({
    domain: [minVal === 0 ? 0 : minVal - pad, maxVal === 0 ? 1 : maxVal + pad],
    range: [innerHeight, 0],
    nice: true,
  });

  const zeroY = yScale(0);

  return (
    <div className="relative" dir="ltr">
      <svg width={width} height={height} role="img">
        <Group left={margin.left} top={margin.top}>
          <line
            x1={0}
            x2={innerWidth}
            y1={zeroY}
            y2={zeroY}
            stroke="var(--border)"
            strokeWidth={1}
          />
          {data.map((d) => {
            const barX = xScale(d.id) ?? 0;
            const barWidth = xScale.bandwidth();
            const valY = yScale(d.value);
            const isNeg = d.negative ?? d.value < 0;
            const y = isNeg && d.value < 0 ? zeroY : Math.min(valY, zeroY);
            const barHeight = Math.max(2, Math.abs(zeroY - valY));
            const isHovered = hovered?.id === d.id;

            return (
              <g
                key={d.id}
                onMouseEnter={() => setHovered(d)}
                onMouseLeave={() => setHovered(null)}
                onFocus={() => setHovered(d)}
                onBlur={() => setHovered(null)}
                onClick={onBarClick ? () => onBarClick(d) : undefined}
                tabIndex={onBarClick ? 0 : undefined}
                onKeyDown={
                  onBarClick
                    ? (e) => {
                        if (e.key === "Enter" || e.key === " ") {
                          e.preventDefault();
                          onBarClick(d);
                        }
                      }
                    : undefined
                }
                className={cn(onBarClick && "cursor-pointer outline-none")}
              >
                <Bar
                  x={barX}
                  y={y}
                  width={barWidth}
                  height={barHeight}
                  rx={3}
                  fill={
                    isNeg
                      ? "var(--color-danger-700)"
                      : isHovered
                        ? "var(--color-steel-900)"
                        : "var(--primary)"
                  }
                />
                <text
                  x={barX + barWidth / 2}
                  y={innerHeight + 18}
                  textAnchor="middle"
                  fontSize={11}
                  fill="var(--muted-foreground)"
                  fontFamily="var(--font-mono)"
                >
                  {d.label}
                </text>
              </g>
            );
          })}
        </Group>
      </svg>

      {hovered ? (
        <div className="pointer-events-none absolute top-0 end-2 rounded-md border border-border bg-card px-2.5 py-1.5 text-caption shadow-sm">
          <div className="font-medium text-foreground">{hovered.label}</div>
          <div className={cn("num", (hovered.negative ?? hovered.value < 0) ? "text-danger-900" : "text-foreground")}>
            {formatValue(hovered.value)}
          </div>
          {hovered.meta ? <div className="text-muted-foreground">{hovered.meta}</div> : null}
        </div>
      ) : null}
    </div>
  );
}

export function BarSeries({
  data,
  height = 220,
  formatValue = (v) => String(v),
  valueColumnHeader = "Value",
  labelColumnHeader = "Label",
  ariaLabel,
  onBarClick,
  className,
}: BarSeriesProps) {
  if (data.length === 0) {
    return null;
  }

  return (
    <div className={cn("w-full min-w-0", className)} aria-label={ariaLabel}>
      <div style={{ height }} className="w-full min-w-0">
        <ParentSize>
          {({ width }) =>
            width > 0 ? (
              <BarSeriesInner
                data={data}
                width={width}
                height={height}
                formatValue={formatValue}
                onBarClick={onBarClick}
              />
            ) : null
          }
        </ParentSize>
      </div>
      <table className="sr-only">
        <thead>
          <tr>
            <th>{labelColumnHeader}</th>
            <th>{valueColumnHeader}</th>
          </tr>
        </thead>
        <tbody>
          {data.map((d) => (
            <tr key={d.id}>
              <td>{d.label}</td>
              <td>{formatValue(d.value)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
