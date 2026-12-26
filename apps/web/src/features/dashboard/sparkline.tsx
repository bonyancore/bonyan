"use client";

import { useId } from "react";
import { curveMonotoneX } from "@visx/curve";
import { ParentSize } from "@visx/responsive";
import { scaleLinear } from "@visx/scale";
import { LinePath } from "@visx/shape";
import { useDirection } from "@/hooks/use-direction";

type Size = { width: number; height: number };

function Spark({
  values,
  width,
  height,
  ariaLabel,
  color = "var(--color-steel-700)",
}: Size & { values: number[]; ariaLabel?: string; color?: string }) {
  const rtl = useDirection() === "rtl";
  const gradientId = useId();
  if (values.length === 0) {
    return null;
  }
  const pad = 4;
  const x = scaleLinear({
    domain: [0, Math.max(1, values.length - 1)],
    range: rtl ? [width - pad, pad] : [pad, width - pad],
  });
  const y = scaleLinear({
    domain: [Math.min(...values), Math.max(...values)],
    range: [height - pad, pad],
  });
  const data = values.map((value, index) => ({ x: x(index), y: y(value) }));
  const last = data[data.length - 1];

  return (
    <svg width={width} height={height} role="img" aria-label={ariaLabel}>
      <defs>
        <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stopColor={color} stopOpacity={0.16} />
          <stop offset="100%" stopColor={color} stopOpacity={0} />
        </linearGradient>
      </defs>
      <path
        d={`M ${data.map((d) => `${d.x},${d.y}`).join(" L ")} L ${last.x},${height} L ${data[0].x},${height} Z`}
        fill={`url(#${gradientId})`}
        stroke="none"
      />
      <LinePath
        data={data}
        x={(d) => d.x}
        y={(d) => d.y}
        curve={curveMonotoneX}
        stroke={color}
        strokeWidth={2}
        strokeLinecap="round"
        fill="none"
      />
      <circle cx={last.x} cy={last.y} r={3.5} fill={color} className="stroke-card" strokeWidth={2} />
    </svg>
  );
}

/**
 * Compact non-interactive trend line (plan UX-006). Always pair it with a text
 * summary in the surrounding UI; the svg also carries an aria-label.
 */
export function Sparkline({
  values,
  ariaLabel,
  color,
}: {
  values: number[];
  ariaLabel?: string;
  color?: string;
}) {
  if (values.length === 0) return null;
  return (
    <div className="h-12 w-full">
      <ParentSize>
        {({ width, height }) =>
          width > 0 ? (
            <Spark
              values={values}
              width={width}
              height={height}
              ariaLabel={ariaLabel}
              color={color}
            />
          ) : null
        }
      </ParentSize>
    </div>
  );
}
