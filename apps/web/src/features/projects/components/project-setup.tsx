"use client";

import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { CheckCircle2, Circle, RefreshCw, SkipForward } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { StatusChip } from "@/components/ui/status-chip";
import { WorkflowStepper, type WorkflowStep } from "@/components/ui/workflow-stepper";
import { PageHeader } from "@/components/shell/page-header";
import {
  useProjectReadiness,
  useProjectSetup,
  useProjectSetupSteps,
} from "../queries";
import { useEvaluateReadiness, useProjectLifecycle, useSetupStepActions } from "../mutations";

export function ProjectSetupWorkspace({ projectId }: { projectId: string }) {
  const t = useTranslations("projectSetup");
  const tWorkPackages = useTranslations("workPackages");
  const { can } = useAuth();
  const canManage = can("core.project.manage");

  const setupQuery = useProjectSetup(projectId);
  const stepsQuery = useProjectSetupSteps(projectId);
  const readinessQuery = useProjectReadiness(projectId);
  const evaluateMutation = useEvaluateReadiness(projectId);
  const stepActions = useSetupStepActions(projectId);
  const lifecycle = useProjectLifecycle(projectId);

  const steps = stepsQuery.data?.data ?? [];
  const readiness = readinessQuery.data?.data;

  const nextBlocker = readiness?.checks?.find(
    (check) => check.isBlocker && check.result !== "Pass",
  );

  const nextStepByCheckKey: Record<string, { label: string; href: string }> = {
    "core.work_packages_exist": { label: tWorkPackages("title"), href: `/projects/${projectId}/work-packages` },
  };
  const nextStepLink = nextBlocker
    ? (nextStepByCheckKey[nextBlocker.checkKey] ?? {
        label: t("stepDescriptions.details"),
        href: `/projects/${projectId}`,
      })
    : null;

  return (
    <div className="space-y-6">
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          <div className="flex items-center gap-2">
            <Button
              onClick={() => evaluateMutation.mutate()}
              disabled={evaluateMutation.isPending}
              className="gap-2"
            >
              <RefreshCw
                className={`h-4 w-4 ${evaluateMutation.isPending ? "animate-spin" : ""}`}
              />
              {t("evaluateReadiness")}
            </Button>
            {readiness?.canActivate && canManage ? (
              <Button
                onClick={() => {
                  const actualStartDate = window.prompt(t("actualStartDate"));
                  if (actualStartDate) lifecycle.activate.mutate({ actualStartDate, override: false });
                }}
                disabled={lifecycle.activate.isPending}
              >
                {t("activateProject")}
              </Button>
            ) : null}
          </div>
        }
      />

      {readiness ? (
        <Card className="p-5">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h3 className="text-sm font-semibold text-[var(--ink)]">
                {t("readinessStatus")}
              </h3>
              <p className="mt-1 text-xs text-[var(--ink-2)]">
                {readiness.canActivate ? t("readyForActivation") : t("incompleteRequirements")}
              </p>
            </div>
            <StatusChip tone={readiness.canActivate ? "ok" : "warn"}>
              {readiness.canActivate ? "READY" : "NOT_READY"}
            </StatusChip>
          </div>
          {readiness.checks && readiness.checks.length > 0 ? (
            <ul className="mt-4 space-y-1.5 text-xs">
              {readiness.checks.map((check, idx) => (
                <li
                  key={check.checkKey ?? idx}
                  className={check.isBlocker ? "text-[var(--danger)]" : "text-[var(--ink-2)]"}
                >
                  {check.messageCode} ({check.stepKey}) — {check.severity}/{check.result}
                  {check.isBlocker ? " [BLOCKER]" : ""}
                </li>
              ))}
            </ul>
          ) : null}
        </Card>
      ) : null}

      {!readiness?.canActivate && nextStepLink ? (
        <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-[var(--warn)] p-4">
          <div>
            <h3 className="text-sm font-semibold text-[var(--ink)]">
              {t("nextStepTitle")}
            </h3>
            <p className="mt-1 text-xs text-[var(--ink-2)]">
              {nextBlocker?.messageCode}
            </p>
          </div>
          <Link href={nextStepLink.href}>
            <Button size="sm">{nextStepLink.label}</Button>
          </Link>
        </Card>
      ) : null}

      {setupQuery.isLoading || stepsQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Card key={i} className="h-20 animate-pulse" />
          ))}
        </div>
      ) : (
        <div className="space-y-4">
          {steps.length > 0 ? (
            <Card className="space-y-3 p-4">
              <Overline>{t("title")}</Overline>
              <WorkflowStepper
                orientation="vertical"
                steps={steps.map<WorkflowStep>((step) => ({
                  id: step.stepKey,
                  label: t.has(`stepDescriptions.${step.stepKey}` as never)
                    ? t(`stepDescriptions.${step.stepKey}` as never)
                    : step.stepKey,
                  state:
                    step.status === "complete"
                      ? "completed"
                      : step.status === "skipped"
                        ? "not-applicable"
                        : "current",
                  hint: step.skipReason ?? undefined,
                }))}
              />
            </Card>
          ) : null}
          <div className="space-y-3">
          {steps.map((step) => {
            const isCompleted = step.status === "complete";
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
                    <div className="text-xs text-[var(--ink-2)]">
                      {t.has(`stepDescriptions.${step.stepKey}` as never) ? t(`stepDescriptions.${step.stepKey}` as never) : step.status}
                    </div>
                    {isSkipped && step.skipReason ? (
                      <div className="text-xs text-[var(--ink-3)]">
                        {t("skipReason")}: {step.skipReason}
                      </div>
                    ) : null}
                  </div>
                </div>

                <div className="flex items-center gap-2">
                  {canManage && !isCompleted && !isSkipped ? (
                    <>
                      <Button
                        size="sm"
                        onClick={() => stepActions.complete.mutate(step.stepKey)}
                        disabled={stepActions.complete.isPending}
                      >
                        {t("complete")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => {
                          const reason = window.prompt(t("skipReason"));
                          if (reason) stepActions.skip.mutate({ step: step.stepKey, reason });
                        }}
                        disabled={stepActions.skip.isPending}
                      >
                        {t("skip")}
                      </Button>
                    </>
                  ) : canManage ? (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => stepActions.reopen.mutate(step.stepKey)}
                      disabled={stepActions.reopen.isPending}
                    >
                      {t("reopen")}
                    </Button>
                  ) : null}
                </div>
              </Card>
            );
          })}
          </div>
        </div>
      )}
    </div>
  );
}
