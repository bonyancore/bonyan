import * as React from "react";
import { cn } from "@/lib/utils";

export interface WorkflowTimelineEvent {
  id: string;
  timestamp: string;
  title: string;
  actor?: string;
  detail?: string;
}

export interface WorkflowTimelineProps {
  events: WorkflowTimelineEvent[];
  emptyLabel?: string;
  className?: string;
}

export function WorkflowTimeline({
  events,
  emptyLabel = "No history yet.",
  className,
}: WorkflowTimelineProps) {
  if (events.length === 0) {
    return <p className={cn("text-caption text-muted-foreground", className)}>{emptyLabel}</p>;
  }
  return (
    <ol className={cn("space-y-3", className)}>
      {events.map((e) => (
        <li key={e.id} className="flex gap-3">
          <div className="mt-1 size-2 shrink-0 rounded-full bg-steel-700" aria-hidden />
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <span className="text-caption font-semibold text-foreground">{e.title}</span>
              <span className="num text-micro text-muted-foreground">{e.timestamp}</span>
            </div>
            {e.actor ? (
              <div className="text-caption text-muted-foreground">by {e.actor}</div>
            ) : null}
            {e.detail ? (
              <div className="text-caption text-muted-foreground">{e.detail}</div>
            ) : null}
          </div>
        </li>
      ))}
    </ol>
  );
}
