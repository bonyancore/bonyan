import * as React from "react";
import { cn } from "@/lib/utils";

export function Progress({ value, className }: { value: number; className?: string }) {
  const v = Math.max(0, Math.min(100, value));
  return (
    <div
      role="progressbar"
      aria-valuenow={v}
      aria-valuemin={0}
      aria-valuemax={100}
      className={cn("relative h-2 overflow-hidden rounded-[1px] bg-track", className)}
    >
      <i className="block h-full bg-primary" style={{ width: `${v}%` }} />
      <span
        aria-hidden
        className="absolute inset-0 opacity-90"
        style={{ background: "linear-gradient(to left,#fff 1.5px,transparent 1.5px) 0 0/5% 100%" }}
      />
    </div>
  );
}
