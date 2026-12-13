"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { resolveErrorKey } from "@/lib/api/errors";
import type { ChangeTenantPlanResponse, TenantDetailDto } from "../api";
import { useChangeTenantPlan, useConfirmPlanDowngrade, usePlans } from "../queries";
import { getPlanChangeKind, usePlanChangeOutcomeMap } from "../status-maps";

function useCountdown(expiresAt?: string | null): string | null {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!expiresAt) return;
    const id = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(id);
  }, [expiresAt]);
  if (!expiresAt) return null;
  const remaining = Math.max(0, Math.floor((new Date(expiresAt).getTime() - now) / 1000));
  const hours = Math.floor(remaining / 3600);
  const minutes = Math.floor((remaining % 3600) / 60);
  const seconds = remaining % 60;
  return `${String(hours).padStart(2, "0")}:${String(minutes).padStart(2, "0")}:${String(seconds).padStart(2, "0")}`;
}

export function TenantPlanTab({
  operatorId,
  tenantId,
  detail,
  canChange,
}: {
  operatorId: string;
  tenantId: string;
  detail: TenantDetailDto;
  canChange: boolean;
}) {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const outcomeMap = usePlanChangeOutcomeMap();

  const { data: plans = [] } = usePlans(operatorId);
  const changePlan = useChangeTenantPlan(operatorId, tenantId);
  const confirmDowngrade = useConfirmPlanDowngrade(operatorId, tenantId);

  const targetPlans = useMemo(
    () =>
      plans.filter(
        (plan) =>
          plan.isAvailableForNewSubscriptions || plan.code === detail.planCode,
      ),
    [plans, detail.planCode],
  );

  const [targetPlan, setTargetPlan] = useState(detail.planCode);
  const [reason, setReason] = useState("");
  const [confirmReason, setConfirmReason] = useState("");
  const [typedConfirmation, setTypedConfirmation] = useState("");
  const [outcome, setOutcome] = useState<ChangeTenantPlanResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  const countdown = useCountdown(outcome?.expiresAt);
  const kind = outcome ? getPlanChangeKind(outcome.status) : null;
  const isDowngrade = targetPlan !== detail.planCode;

  const submitPlanChange = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    try {
      const response = await changePlan.mutateAsync({
        targetPlanCode: targetPlan,
        reason: reason.trim(),
      });
      if (getPlanChangeKind(response.status) === "Applied") {
        push(t("planUpdated"), "ok");
        setReason("");
        setOutcome(null);
      } else {
        setOutcome(response);
      }
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  const submitConfirmation = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!outcome?.reviewId) return;
    setError(null);
    try {
      const response = await confirmDowngrade.mutateAsync({
        reviewId: outcome.reviewId,
        reason: confirmReason.trim(),
      });
      if (getPlanChangeKind(response.status) === "Applied") {
        setOutcome(null);
        setConfirmReason("");
        setTypedConfirmation("");
        setReason("");
        push(t("planDowngradeConfirmed"), "ok");
      } else {
        setOutcome(response);
      }
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  const canConfirm =
    Boolean(outcome?.reviewId) &&
    confirmReason.trim().length > 0 &&
    (kind !== "UsageVerificationUnavailable" ||
      typedConfirmation.trim() === outcome?.targetPlanCode);

  return (
    <div className="space-y-4">
      <Card className="space-y-3 p-6">
        <h2 className="text-h2 font-semibold text-foreground">{t("changePlanTitle")}</h2>
        <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <dt className="text-overline text-ink-600">{t("currentPlanLabel")}</dt>
            <dd className="num font-mono text-ui font-semibold">{detail.planCode}</dd>
          </div>
          <div>
            <dt className="text-overline text-ink-600">{t("entitlementsVersion")}</dt>
            <dd className="num font-mono text-ui font-semibold">{detail.entitlementsVersion}</dd>
          </div>
        </dl>

        {outcome ? (
          <div className="space-y-2">
            <div className="flex flex-wrap items-center gap-2">
              <StatusChip tone={outcomeMap[kind ?? "Applied"].tone}>
                {outcomeMap[kind ?? "Applied"].label}
              </StatusChip>
              <span className="num font-mono text-caption text-muted-foreground">
                {outcome.currentPlanCode} → {outcome.targetPlanCode}
              </span>
            </div>
            {kind === "ExceedsUsage" ? (
              <InfoBanner tone="danger" title={t("exceedsUsageTitle")}>
                <div className="space-y-1">
                  <p>{t("exceedsUsageExplain")}</p>
                  <ul className="num font-mono text-caption">
                    {(outcome.violations ?? []).map((violation) => (
                      <li key={violation.metric}>
                        {violation.metric}: {violation.currentUsage} / {violation.targetLimit}
                      </li>
                    ))}
                  </ul>
                </div>
              </InfoBanner>
            ) : null}
            {kind === "PendingConfirmation" ? (
              <InfoBanner tone="warn" title={t("pendingConfirmTitle")}>
                {t("pendingExplain")}
                {countdown ? (
                  <div className="num mt-1 font-mono text-caption">
                    {t("expiresAtLabel")}: {countdown}
                  </div>
                ) : null}
              </InfoBanner>
            ) : null}
            {kind === "UsageVerificationUnavailable" ? (
              <InfoBanner tone="warn" title={t("usageUnavailable")}>
                <div className="space-y-1">
                  <p>
                    {t("usageUnavailableDetail", {
                      currentPlan: outcome.currentPlanCode,
                      targetPlan: outcome.targetPlanCode,
                    })}
                  </p>
                  <p className="font-medium text-foreground">{t("usageTypedHint")}</p>
                </div>
              </InfoBanner>
            ) : null}
          </div>
        ) : null}

        {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}

        {!canChange ? (
          <p className="text-caption text-muted-foreground">{t("readOnlyNotice")}</p>
        ) : (
          <form onSubmit={submitPlanChange} className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="target-plan" label={t("targetPlanLabel")} required>
                <Select
                  id="target-plan"
                  value={targetPlan}
                  onChange={(event) => setTargetPlan(event.target.value)}
                >
                  {targetPlans.map((plan) => (
                    <option key={plan.code} value={plan.code}>
                      {locale === "ar" ? plan.nameAr : plan.nameEn} ({plan.code})
                    </option>
                  ))}
                </Select>
              </Field>
              <Field id="plan-reason" label={t("reasonLabel")} required>
                <Input
                  id="plan-reason"
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                  required
                />
              </Field>
            </div>
            <p className="text-caption text-muted-foreground">
              {isDowngrade ? t("downgradeNotice") : t("upgradeNotice")}
            </p>
            <Button type="submit" disabled={changePlan.isPending || !reason.trim()}>
              {t("submitPlanChange")}
            </Button>
          </form>
        )}

        {outcome?.reviewId &&
        (kind === "PendingConfirmation" || kind === "UsageVerificationUnavailable") ? (
          <form onSubmit={submitConfirmation} className="space-y-3 border-t border-border pt-3">
            <h3 className="text-h2 font-semibold text-foreground">{t("confirmDowngrade")}</h3>
            {kind === "UsageVerificationUnavailable" ? (
              <Field id="typed-confirm" label={t("confirmTypedLabel", { code: outcome.targetPlanCode })} required>
                <Input
                  id="typed-confirm"
                  className="num font-mono"
                  value={typedConfirmation}
                  onChange={(event) => setTypedConfirmation(event.target.value)}
                  autoComplete="off"
                />
              </Field>
            ) : null}
            <Field id="confirm-reason" label={t("reasonLabel")} required>
              <Textarea
                id="confirm-reason"
                value={confirmReason}
                onChange={(event) => setConfirmReason(event.target.value)}
                required
              />
            </Field>
            <Button type="submit" disabled={!canConfirm || confirmDowngrade.isPending}>
              {t("confirmDowngrade")}
            </Button>
          </form>
        ) : null}
      </Card>
    </div>
  );
}
