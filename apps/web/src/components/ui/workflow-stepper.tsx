import * as React from "react";
import { CheckCircle2, Circle, XCircle } from "lucide-react";
import { cn } from "@/lib/utils";

export type WorkflowStepState = "completed" | "current" | "blocked" | "upcoming" | "not-applicable";

export interface WorkflowStep {
  id: string;
  label: string;
  state: WorkflowStepState;
}

export interface WorkflowStepperProps {
  steps: WorkflowStep[];
  className?: string;
}

const STATE_STYLES: Record<WorkflowStepState, string> = {
  completed: "text-ok-600",
  current: "text-primary",
  blocked: "text-danger-700",
  upcoming: "text-muted-foreground",
  "not-applicable": "text-muted-foreground/50",
};

export function WorkflowStepper({ steps, className }: WorkflowStepperProps) {
  return (
    <ol className={cn("flex flex-wrap items-center gap-2", className)}>
      {steps.map((step, i) => {
        const Icon =
          step.state === "completed"
            ? CheckCircle2
            : step.state === "blocked"
              ? XCircle
              : Circle;
        return (
          <li
            key={step.id}
            className={cn(
              "flex items-center gap-1.5 text-caption font-medium",
              STATE_STYLES[step.state],
            )}
          >
            <Icon className="size-4 shrink-0" aria-hidden />
            <span>{step.label}</span>
            {i < steps.length - 1 ? (
              <span className="ms-1 text-muted-foreground/40" aria-hidden>
                →
              </span>
            ) : null}
          </li>
        );
      })}
    </ol>
  );
}
