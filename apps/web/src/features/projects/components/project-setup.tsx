"use client";

import { useLocale } from "next-intl";
import { CheckCircle2, Circle, RefreshCw, SkipForward } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import {
  useProjectReadiness,
  useProjectSetup,
  useProjectSetupSteps,
} from "../queries";
import { useEvaluateReadiness, useSetupStepActions } from "../mutations";

export function ProjectSetupWorkspace({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";

  const setupQuery = useProjectSetup(projectId);
  const stepsQuery = useProjectSetupSteps(projectId);
  const readinessQuery = useProjectReadiness(projectId);
  const evaluateMutation = useEvaluateReadiness(projectId);
  const stepActions = useSetupStepActions(projectId);

  const steps = stepsQuery.data?.data ?? [];
  const readiness = readinessQuery.data?.data;

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={isAr ? "إعداد المشروع والجاهزية" : "Project Setup & Readiness"}
        subtitle={
          isAr
            ? "استكمال خطوات الإعداد والتحقق من جاهزية التشغيل"
            : "Complete setup steps and evaluate operational readiness"
        }
        actions={
          <Button
            onClick={() => evaluateMutation.mutate()}
            disabled={evaluateMutation.isPending}
            className="gap-2"
          >
            <RefreshCw
              className={`h-4 w-4 ${evaluateMutation.isPending ? "animate-spin" : ""}`}
            />
            {isAr ? "تقييم الجاهزية" : "Evaluate Readiness"}
          </Button>
        }
      />

      {readiness ? (
        <Card className="p-5">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h3 className="text-sm font-semibold text-[var(--ink)]">
                {isAr ? "حالة الجاهزية" : "Readiness Status"}
              </h3>
              <p className="mt-1 text-xs text-[var(--ink-2)]">
                {readiness.canActivate
                  ? isAr
                    ? "المشروع جاهز للتشغيل"
                    : "Project is ready for activation"
                  : isAr
                    ? "توجد متطلبات غير مكتملة"
                    : "There are incomplete requirements"}
              </p>
            </div>
            <Chip>{readiness.canActivate ? "READY" : "NOT_READY"}</Chip>
          </div>
          {readiness.checks && readiness.checks.length > 0 ? (
            <ul className="mt-4 space-y-1.5 text-xs">
              {readiness.checks.map((check, idx) => (
                <li
                  key={check.code ?? idx}
                  className={check.passed ? "text-[var(--brand)]" : "text-[var(--danger)]"}
                >
                  {check.message ?? check.code}
                </li>
              ))}
            </ul>
          ) : null}
        </Card>
      ) : null}

      {setupQuery.isLoading || stepsQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Card key={i} className="h-20 animate-pulse" />
          ))}
        </div>
      ) : (
        <div className="space-y-3">
          {steps.map((step) => {
            const isCompleted = step.status === "completed";
            const isSkipped = step.status === "skipped";
            return (
              <Card key={step.stepKey} className="flex flex-wrap items-center justify-between gap-4 p-4">
                <div className="flex items-center gap-3">
                  {isCompleted ? (
                    <CheckCircle2 className="h-5 w-5 text-[var(--brand)]" />
                  ) : isSkipped ? (
                    <SkipForward className="h-5 w-5 text-[var(--ink-3)]" />
                  ) : (
                    <Circle className="h-5 w-5 text-[var(--ink-3)]" />
                  )}
                  <div>
                    <div className="font-medium text-[var(--ink)]">{step.stepKey}</div>
                    <div className="text-xs text-[var(--ink-2)]">{step.status}</div>
                  </div>
                </div>

                <div className="flex items-center gap-2">
                  {!isCompleted ? (
                    <Button
                      size="sm"
                      onClick={() => stepActions.complete.mutate(step.stepKey)}
                      disabled={stepActions.complete.isPending}
                    >
                      {isAr ? "إكمال" : "Complete"}
                    </Button>
                  ) : (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => stepActions.reopen.mutate(step.stepKey)}
                      disabled={stepActions.reopen.isPending}
                    >
                      {isAr ? "إعادة فتح" : "Reopen"}
                    </Button>
                  )}
                </div>
              </Card>
            );
          })}
        </div>
      )}
    </div>
  );
}
