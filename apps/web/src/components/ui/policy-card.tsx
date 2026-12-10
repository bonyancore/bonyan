import * as React from "react";
import { Card } from "./card";
import { StatusChip, type StatusChipProps } from "./status-chip";
import { cn } from "@/lib/utils";

export interface PolicyCardProps extends React.HTMLAttributes<HTMLDivElement> {
  statusLabel: string;
  statusTone?: StatusChipProps["tone"];
  title: string;
  sentence: string;
  meta?: React.ReactNode;
  action?: React.ReactNode;
}

export function PolicyCard({
  statusLabel,
  statusTone = "ok",
  title,
  sentence,
  meta,
  action,
  className,
  ...props
}: PolicyCardProps) {
  return (
    <Card className={cn("flex flex-col justify-between gap-4 p-5", className)} {...props}>
      <div className="space-y-2.5">
        <div className="flex items-center justify-between gap-2">
          <StatusChip tone={statusTone}>{statusLabel}</StatusChip>
          {meta ? <span className="text-caption text-muted-foreground">{meta}</span> : null}
        </div>
        <h3 className="text-h2 text-foreground">{title}</h3>
        <p className="text-ui text-muted-foreground">{sentence}</p>
      </div>
      {action ? <div className="flex items-center justify-end">{action}</div> : null}
    </Card>
  );
}
