"use client";

import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";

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

const STATUS_TONE: Record<JourneyStageStatus, string> = {
  not_created: "bg-muted text-muted-foreground",
  in_progress: "bg-info-100 text-info-700",
  completed: "bg-success-100 text-success-700",
  blocked: "bg-danger-100 text-danger-700",
  not_applicable: "bg-muted text-muted-foreground opacity-60",
};

export function ProcurementJourney({ stages }: { stages: JourneyStage[] }) {
  return (
    <Card className="space-y-3 p-4">
      <p className="text-caption font-medium text-muted-foreground">Procurement journey</p>
      <ol className="flex flex-wrap items-center gap-2">
        {stages.map((stage, idx) => (
          <li key={stage.key} className="flex items-center gap-2">
            <div className={`rounded-full px-3 py-1 text-caption font-medium ${STATUS_TONE[stage.status]}`}>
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
            </div>
            {idx < stages.length - 1 ? <span className="text-muted-foreground">→</span> : null}
          </li>
        ))}
      </ol>
    </Card>
  );
}
