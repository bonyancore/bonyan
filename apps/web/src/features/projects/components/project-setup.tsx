"use client";

import { useTranslations } from "next-intl";
import { useState } from "react";
import { useAuth } from "@/features/auth/auth-provider";
import { CheckCircle2, Circle, RefreshCw, SkipForward } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import {
  useProjectReadiness,
  useProjectSetup,
  useProjectSetupSteps,
} from "../queries";
import { useEvaluateReadiness, useProjectLifecycle, useSetupStepActions } from "../mutations";

export function ProjectSetupWorkspace({ projectId }: { projectId: string }) {
  const t = useTranslations("projectSetup");
  const tCommon = useTranslations("common");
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

  const [activateOpen, setActivateOpen] = useState(false);
  const [actualStartDate, setActualStartDate] = useState(
    new Date().toISOString().slice(0, 10),
  );
  const [skipTarget, setSkipTarget] = useState<string | null>(null);
  const [skipReason, setSkipReason] = useState("");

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
                onClick={() => setActivateOpen(true)}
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
              <h3 className="text-sm font-semibold text-foreground">
                {t("readinessStatus")}
              </h3>
              <p className="mt-1 text-xs text-ink-700">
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
                  className={check.isBlocker ? "text-destructive" : "text-ink-700"}
                >
                  {check.messageCode} ({check.stepKey}) — {check.result}
                  {check.isBlocker ? " [BLOCKER]" : ""}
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
                    <CheckCircle2 className="h-5 w-5 text-primary" />
                  ) : isSkipped ? (
                    <SkipForward className="h-5 w-5 text-muted-foreground" />
                  ) : (
                    <Circle className="h-5 w-5 text-muted-foreground" />
                  )}
                  <div>
                    <div className="font-medium text-foreground">{step.stepKey}</div>
                    <div className="text-xs text-ink-700">
                      {t.has(`stepDescriptions.${step.stepKey}` as never) ? t(`stepDescriptions.${step.stepKey}` as never) : step.status}
                    </div>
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
                          setSkipTarget(step.stepKey);
                          setSkipReason("");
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
      )}

      <ConfirmDialog
        open={activateOpen}
        onOpenChange={setActivateOpen}
        title={t("activateProject")}
        confirmLabel={t("activateProject")}
        cancelLabel={tCommon("cancel")}
        loading={lifecycle.activate.isPending}
        onConfirm={() => {
          if (!actualStartDate) return;
          lifecycle.activate.mutate(
            { actualStartDate, override: false },
            { onSuccess: () => setActivateOpen(false) },
          );
        }}
      >
        <Field id="actual-start-date" label={t("actualStartDate")}>
          <Input
            id="actual-start-date"
            type="date"
            value={actualStartDate}
            onChange={(e) => setActualStartDate(e.target.value)}
          />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(skipTarget)}
        onOpenChange={(open) => {
          if (!open) setSkipTarget(null);
        }}
        title={t("skip")}
        confirmLabel={t("skip")}
        cancelLabel={tCommon("cancel")}
        loading={stepActions.skip.isPending}
        disabled={!skipReason.trim()}
        onConfirm={() => {
          if (!skipTarget || !skipReason.trim()) return;
          stepActions.skip.mutate(
            { step: skipTarget, reason: skipReason.trim() },
            { onSuccess: () => setSkipTarget(null) },
          );
        }}
      >
        <Field id="skip-reason" label={t("skipReason")}>
          <Input
            id="skip-reason"
            value={skipReason}
            onChange={(e) => setSkipReason(e.target.value)}
          />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
