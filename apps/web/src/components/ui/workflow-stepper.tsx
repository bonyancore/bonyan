import * as React from "react";
import { AlertTriangle, Check, Circle, Minus, X } from "lucide-react";
import { cn } from "@/lib/utils";

export type WorkflowStepState =
  | "completed"
  | "current"
  | "blocked"
  | "waiting"
  | "upcoming"
  | "not-applicable";

export interface WorkflowStep {
  id: string;
  label: string;
  state: WorkflowStepState;
  /** Optional waiting owner / reason shown under the label. */
  hint?: string;
}

export interface WorkflowStepperProps {
  steps: WorkflowStep[];
  /** Vertical layout for narrow screens and drawers. */
  orientation?: "horizontal" | "vertical";
  className?: string;
}

const STATE_STYLES: Record<WorkflowStepState, { node: string; label: string; connector: string }> = {
  completed: {
    node: "border-ok-600 bg-ok-100 text-ok-800",
    label: "text-foreground",
    connector: "bg-ok-600",
  },
  current: {
    node: "border-primary bg-primary text-primary-foreground",
    label: "font-semibold text-foreground",
    connector: "bg-sand-400",
  },
  blocked: {
    node: "border-danger-700 bg-danger-100 text-danger-900",
    label: "text-danger-900",
    connector: "bg-sand-400",
  },
  waiting: {
    node: "border-purple-600 bg-purple-100 text-purple-800",
    label: "text-foreground",
    connector: "bg-sand-400",
  },
  upcoming: {
    node: "border-sand-400 bg-card text-muted-foreground",
    label: "text-muted-foreground",
    connector: "bg-sand-400",
  },
  "not-applicable": {
    node: "border-sand-300 bg-muted text-muted-foreground/60",
    label: "text-muted-foreground/60 line-through",
    connector: "bg-sand-300",
  },
};

function StepIcon({ state }: { state: WorkflowStepState }) {
  switch (state) {
    case "completed":
      return <Check className="size-3" aria-hidden />;
    case "blocked":
      return <X className="size-3" aria-hidden />;
    case "waiting":
      return <AlertTriangle className="size-3" aria-hidden />;
    case "not-applicable":
      return <Minus className="size-3" aria-hidden />;
    default:
      return <Circle className="size-2.5" aria-hidden />;
  }
}

/**
 * Connected workflow progression (plan UX-004). Connector strokes use logical
 * spacing, so RTL keeps reading order. The current step sets aria-current.
 */
export function WorkflowStepper({
  steps,
  orientation = "horizontal",
  className,
}: WorkflowStepperProps) {
  const vertical = orientation === "vertical";
  return (
    <ol
      className={cn(
        vertical ? "flex flex-col" : "flex items-start gap-0 overflow-x-auto",
        className,
      )}
    >
      {steps.map((step, i) => {
        const styles = STATE_STYLES[step.state];
        const isLast = i === steps.length - 1;
        return (
          <li
            key={step.id}
            aria-current={step.state === "current" ? "step" : undefined}
            data-state={step.state}
            className={cn(
              "relative flex items-start gap-2 text-caption",
              vertical ? "pb-4 last:pb-0" : "min-w-[7rem] flex-1",
            )}
          >
            <div className={cn("flex flex-col items-center", vertical && "self-stretch")}>
              <span
                className={cn(
                  "z-10 inline-flex size-5 shrink-0 items-center justify-center rounded-full border-2",
                  styles.node,
                )}
              >
                <StepIcon state={step.state} />
              </span>
              {vertical && !isLast ? (
                <span
                  aria-hidden
                  className={cn("mt-1 w-0.5 flex-1 rounded-full", styles.connector)}
                  style={{ minHeight: "1rem" }}
                />
              ) : null}
            </div>

            <div className={cn("min-w-0", vertical ? "flex-1" : "")}>
              <span className={cn("block leading-5", styles.label)}>{step.label}</span>
              {step.hint ? (
                <span className="block text-micro text-muted-foreground">{step.hint}</span>
              ) : null}
            </div>

            {!isLast && !vertical ? (
              <span
                aria-hidden
                className={cn(
                  "mx-2 mt-2.5 hidden h-0.5 min-w-4 flex-1 rounded-full sm:block",
                  styles.connector,
                )}
              />
            ) : null}
          </li>
        );
      })}
    </ol>
  );
}
