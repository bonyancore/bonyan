import * as React from "react";
import { Card, Overline } from "./card";
import { cn } from "@/lib/utils";

export interface StatTileProps extends React.HTMLAttributes<HTMLDivElement> {
  label: string;
  value: React.ReactNode;
  hint?: React.ReactNode;
  tone?: "default" | "ok" | "warn" | "danger" | "info";
}

const TONE_CLASSES: Record<NonNullable<StatTileProps["tone"]>, string> = {
  default: "text-foreground",
  ok: "text-ok-800",
  warn: "text-warn-900",
  danger: "text-danger-900",
  info: "text-info-900",
};

export function StatTile({
  label,
  value,
  hint,
  tone = "default",
  className,
  ...props
}: StatTileProps) {
  return (
    <Card className={cn("p-4", className)} {...props}>
      <Overline>{label}</Overline>
      <div className={cn("num text-[26px] font-semibold leading-tight", TONE_CLASSES[tone])}>
        {value}
      </div>
      {hint ? <div className="mt-1 text-caption text-muted-foreground">{hint}</div> : null}
    </Card>
  );
}
