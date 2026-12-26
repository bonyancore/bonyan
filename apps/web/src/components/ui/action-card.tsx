import * as React from "react";
import { Card } from "./card";
import type { ChipProps } from "./chip";
import { StatusChip } from "./status-chip";
import { cn } from "@/lib/utils";

export interface ActionCardProps {
  chipLabel?: string;
  chipTone?: ChipProps["tone"];
  title: string;
  description: string;
  action?: React.ReactNode;
  className?: string;
}

export function ActionCard({
  chipLabel,
  chipTone = "neutral",
  title,
  description,
  action,
  className,
}: ActionCardProps) {
  return (
    <Card className={cn("flex h-full flex-col gap-3 p-4", className)}>
      {chipLabel ? (
        <div>
          <StatusChip tone={chipTone}>{chipLabel}</StatusChip>
        </div>
      ) : null}
      <div className="space-y-1">
        <h3 className="text-ui font-semibold text-foreground">{title}</h3>
        <p className="text-caption text-muted-foreground">{description}</p>
      </div>
      {action ? <div className="mt-auto pt-1">{action}</div> : null}
    </Card>
  );
}
