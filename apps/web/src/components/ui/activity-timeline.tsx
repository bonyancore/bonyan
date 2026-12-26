import * as React from "react";
import { cn } from "@/lib/utils";
import type { SemanticState } from "@/lib/status";
import { WorkflowTimeline } from "./workflow-timeline";

export interface ActivityItem {
  id: string;
  timestamp: string;
  actor?: string;
  action: string;
  target?: string;
  state?: SemanticState;
  href?: string;
  linkLabel?: string;
}

export interface ActivityTimelineProps {
  items: ActivityItem[];
  emptyLabel?: string;
  className?: string;
}

/**
 * Activity list built on the canonical connected timeline rail (plan UX-004).
 */
export function ActivityTimeline({
  items,
  emptyLabel = "No activity yet.",
  className,
}: ActivityTimelineProps) {
  return (
    <WorkflowTimeline
      variant="compact"
      emptyLabel={emptyLabel}
      className={cn(className)}
      events={items.map((it) => ({
        id: it.id,
        timestamp: it.timestamp,
        title: `${it.actor ?? "System"} ${it.action}${it.target ? ` ${it.target}` : ""}`,
        actor: undefined,
        state: it.state,
        href: it.href,
        linkLabel: it.linkLabel,
      }))}
    />
  );
}
