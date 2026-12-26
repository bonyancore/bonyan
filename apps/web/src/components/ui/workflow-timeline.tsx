import * as React from "react";
import { AlertTriangle, Check, Circle, Clock, X } from "lucide-react";
import { Link } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import {
  STATE_CONNECTOR_CLASS,
  STATE_NODE_CLASS,
  type SemanticState,
} from "@/lib/status";

export interface WorkflowTimelineEvent {
  id: string;
  timestamp: string;
  title: string;
  actor?: string;
  detail?: string;
  /** Semantic state of this event. Defaults to `completed` for history events. */
  state?: SemanticState;
  /** Optional source-record link. */
  href?: string;
  linkLabel?: string;
}

export interface WorkflowTimelineProps {
  events: WorkflowTimelineEvent[];
  emptyLabel?: string;
  /** Compact rail for cards; full for detail pages. */
  variant?: "compact" | "full";
  /** Keep the most recent N events visible and fold older ones into a disclosure. */
  maxVisible?: number;
  /** Label for the disclosure that reveals older events. */
  olderLabel?: string;
  className?: string;
}

function NodeIcon({ state }: { state: SemanticState }) {
  switch (state) {
    case "completed":
      return <Check className="size-3" aria-hidden />;
    case "blocked":
    case "rejected":
      return <X className="size-3" aria-hidden />;
    case "attention":
      return <AlertTriangle className="size-3" aria-hidden />;
    case "inProgress":
    case "waiting":
      return <Clock className="size-3" aria-hidden />;
    default:
      return <Circle className="size-2.5" aria-hidden />;
  }
}

/**
 * Canonical connected workflow/activity timeline (plan UX-004).
 * Node colour, shape and icon carry state so meaning never depends on colour.
 */
export function WorkflowTimeline({
  events,
  emptyLabel = "No history yet.",
  variant = "full",
  maxVisible,
  olderLabel,
  className,
}: WorkflowTimelineProps) {
  if (events.length === 0) {
    return <p className={cn("text-caption text-muted-foreground", className)}>{emptyLabel}</p>;
  }
  const compact = variant === "compact";
  const fold = maxVisible != null && events.length > maxVisible;
  const visible = fold ? events.slice(events.length - maxVisible) : events;
  const older = fold ? events.slice(0, events.length - maxVisible) : [];
  const renderEvent = (e: WorkflowTimelineEvent, isLast: boolean) => {
    const state = e.state ?? "completed";
    return (
      <li
        key={e.id}
        className={cn("relative flex gap-3", compact ? "" : "pb-4 last:pb-0")}
        data-state={state}
      >
        <div className="flex flex-col items-center">
          <span
            className={cn(
              "z-10 mt-0.5 inline-flex size-5 shrink-0 items-center justify-center rounded-full border-2",
              STATE_NODE_CLASS[state],
            )}
          >
            <NodeIcon state={state} />
          </span>
          {!isLast ? (
            <span
              aria-hidden
              className={cn(
                "mt-1 w-0.5 flex-1 rounded-full",
                compact ? "min-h-4" : "min-h-6",
                STATE_CONNECTOR_CLASS[state],
              )}
            />
          ) : null}
        </div>
        <div className={cn("min-w-0", compact ? "pb-0.5" : "pb-1")}>
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-caption font-semibold text-foreground">{e.title}</span>
            <span className="num text-micro font-normal text-muted-foreground">
              {e.timestamp}
            </span>
          </div>
          {e.actor ? (
            <div className="text-caption text-muted-foreground">{e.actor}</div>
          ) : null}
          {e.detail ? (
            <div className="text-caption text-muted-foreground">{e.detail}</div>
          ) : null}
          {e.href ? (
            <Link
              href={e.href}
              className="text-caption font-medium text-primary underline-offset-2 hover:underline"
            >
              {e.linkLabel ?? e.href}
            </Link>
          ) : null}
        </div>
      </li>
    );
  };
  return (
    <ol className={cn(compact ? "space-y-3" : "space-y-0", className)}>
      {older.length > 0 ? (
        <li className="relative flex gap-3 pb-4">
          <div className="flex flex-col items-center">
            <span
              aria-hidden
              className="z-10 mt-0.5 inline-flex size-5 shrink-0 items-center justify-center rounded-full border-2 border-border bg-sand-50"
            />
            <span
              aria-hidden
              className="mt-1 w-0.5 min-h-6 flex-1 rounded-full border-s border-dashed border-border"
            />
          </div>
          <details className="min-w-0">
            <summary className="cursor-pointer text-caption font-medium text-primary">
              {olderLabel ?? `Show ${older.length} older events`}
            </summary>
            <ol className="mt-3 space-y-0">
              {older.map((e) => renderEvent(e, false))}
            </ol>
          </details>
        </li>
      ) : null}
      {visible.map((e, index) => {
        const isLast = index === visible.length - 1;
        return renderEvent(e, isLast);
      })}
    </ol>
  );
}
