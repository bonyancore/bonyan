import * as React from "react";
import { cn } from "@/lib/utils";

export interface ActivityItem {
  id: string;
  timestamp: string;
  actor?: string;
  action: string;
  target?: string;
}

export interface ActivityTimelineProps {
  items: ActivityItem[];
  emptyLabel?: string;
  className?: string;
}

export function ActivityTimeline({
  items,
  emptyLabel = "No activity yet.",
  className,
}: ActivityTimelineProps) {
  if (items.length === 0) {
    return <p className={cn("text-caption text-muted-foreground", className)}>{emptyLabel}</p>;
  }
  return (
    <ol className={cn("space-y-2", className)}>
      {items.map((it) => (
        <li key={it.id} className="flex gap-3 text-caption">
          <span className="num shrink-0 text-muted-foreground">{it.timestamp}</span>
          <span className="min-w-0">
            <span className="font-medium text-foreground">{it.actor ?? "System"}</span>{" "}
            <span className="text-muted-foreground">{it.action}</span>
            {it.target ? <span className="text-foreground"> {it.target}</span> : null}
          </span>
        </li>
      ))}
    </ol>
  );
}
