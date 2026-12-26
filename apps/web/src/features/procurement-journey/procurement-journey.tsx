"use client";

import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";
import {
  STATE_CONNECTOR_CLASS,
  STATE_NODE_CLASS,
  type SemanticState,
} from "@/lib/status";
import type { WorkflowStepState } from "@/components/ui/workflow-stepper";

export type JourneyStageStatus =
  | "not_created"
  | "in_progress"
  | "completed"
  | "blocked"
  | "not_applicable";

export interface JourneyStage {
  key: string;
  label: string;
  href?: string | null;
  recordLabel?: string | null;
  status: JourneyStageStatus;
}

const STATE_BY_STATUS: Record<JourneyStageStatus, SemanticState> = {
  not_created: "neutral",
  in_progress: "inProgress",
  completed: "completed",
  blocked: "blocked",
  not_applicable: "cancelled",
};

export const STEP_STATE_BY_JOURNEY: Record<JourneyStageStatus, WorkflowStepState> = {
  not_created: "upcoming",
  in_progress: "current",
  completed: "completed",
  blocked: "blocked",
  not_applicable: "not-applicable",
};

export function ProcurementJourney({ stages }: { stages: JourneyStage[] }) {
  const t = useTranslations("procurementJourney");
  return (
    <Card className="space-y-3 p-4">
      <p className="text-caption font-medium text-muted-foreground">{t("title")}</p>
      <ol className="flex flex-wrap items-center gap-y-3">
        {stages.map((stage, idx) => {
          const state = STATE_BY_STATUS[stage.status];
          return (
            <li key={stage.key} className="flex items-center">
              <span
                data-state={state}
                className={`inline-flex items-center gap-1.5 rounded-md border px-2.5 py-1 text-caption font-medium ${STATE_NODE_CLASS[state]}`}
              >
                <span className="size-1.5 rounded-[1px] bg-current" aria-hidden />
                {stage.href ? (
                  <Link href={stage.href} className="hover:underline">
                    {stage.label}
                    {stage.recordLabel ? `: ${stage.recordLabel}` : ""}
                  </Link>
                ) : (
                  <>
                    {stage.label}
                    {stage.recordLabel ? `: ${stage.recordLabel}` : ""}
                  </>
                )}
              </span>
              {idx < stages.length - 1 ? (
                <span
                  aria-hidden
                  className={`mx-1.5 h-0.5 w-4 rounded-full ${STATE_CONNECTOR_CLASS[state]}`}
                />
              ) : null}
            </li>
          );
        })}
      </ol>
    </Card>
  );
}
