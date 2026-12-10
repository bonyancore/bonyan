"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useModuleReadOnly } from "@/features/entitlements";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { useDecideApproval } from "./mutations";
import { getRecordTypeLabel } from "./policy-sentence";
import { useApprovalInstance } from "./queries";

export function ApprovalDecision({ instanceId }: { instanceId: string }) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const canDecide = useCan(PERMISSIONS.APPROVAL_DECIDE);
  const isReadOnly = useModuleReadOnly();
  const { resolveUserName } = useUserDirectory();

  const { data: instance, isLoading, isError, error, refetch } = useApprovalInstance(instanceId);
  const decide = useDecideApproval(instanceId);

  const [comment, setComment] = useState("");
  const [rejectMode, setRejectMode] = useState(false);
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  if (isLoading) {
    return <Card className="h-56 animate-pulse p-6" />;
  }

  if (isError || !instance) {
    return (
      <InfoBanner
        tone="danger"
        action={
          <Button size="sm" variant="outline" onClick={() => refetch()}>
            {tCommon("retry")}
          </Button>
        }
      >
        {error ? tErrors(resolveErrorKey(error)) : t("decisionLoadError")}
      </InfoBanner>
    );
  }

  const isSelf = Boolean(userId && instance.requestedBy === userId);
  const isPending = instance.status.toLowerCase() === "pending";
  const controlsDisabled =
    !canDecide || isReadOnly || isSelf || !isPending || decide.isPending;

  const handleDecision = async (decision: "approve" | "reject") => {
    setReasonError(null);
    setConflictBanner(null);
    setActionError(null);

    if (decision === "reject" && !rejectMode) {
      setRejectMode(true);
      return;
    }

    if (decision === "reject" && !comment.trim()) {
      setReasonError(t("rejectReasonRequired"));
      return;
    }

    try {
      await decide.mutateAsync({
        decision,
        rowVersion: instance.rowVersion,
        comment: comment.trim() || undefined,
      });
      push(decision === "approve" ? t("approvedSuccess") : t("rejectedSuccess"), "ok");
      setRejectMode(false);
      setComment("");
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) {
        setConflictBanner(t("conflictRefetched"));
        await refetch();
      } else {
        setActionError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  const statusTone =
    instance.status.toLowerCase() === "approved"
      ? "ok"
      : instance.status.toLowerCase() === "rejected"
        ? "danger"
        : "warn";

  return (
    <div className="space-y-6">
      <PageHeader
        title={t("decisionTitle")}
        subtitle={`${getRecordTypeLabel(instance.recordType, locale)} · ${instance.policyCode} v${instance.policyVersion}`}
      />

      {conflictBanner ? <InfoBanner tone="warn">{conflictBanner}</InfoBanner> : null}
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {isSelf && isPending ? (
        <InfoBanner tone="warn">{t("selfApprovalHint")}</InfoBanner>
      ) : null}

      <Card className="space-y-5 p-6">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <div className="text-overline text-ink-600">{t("recordLabel")}</div>
            <div className="mt-1 font-semibold text-foreground">
              {getRecordTypeLabel(instance.recordType, locale)}
            </div>
          </div>
          <div>
            <div className="text-overline text-ink-600">{t("amountLabel")}</div>
            <div className="num mt-1 font-semibold text-foreground">
              {instance.amount.toLocaleString("en-US")} {instance.currency}
            </div>
          </div>
          <div>
            <div className="text-overline text-ink-600">{t("requesterLabel")}</div>
            <div className="mt-1 font-medium text-foreground">
              {resolveUserName(instance.requestedBy)}
            </div>
          </div>
          <div>
            <div className="text-overline text-ink-600">{t("statusLabel")}</div>
            <div className="mt-1">
              <StatusChip tone={statusTone}>{instance.status}</StatusChip>
            </div>
          </div>
        </div>

        <div>
          <div className="text-overline text-ink-600">{t("approversLabel")}</div>
          <div className="mt-1.5 flex flex-wrap gap-1.5">
            {instance.approverIds.map((id) => (
              <StatusChip key={id} tone="neutral">
                {resolveUserName(id)}
              </StatusChip>
            ))}
          </div>
        </div>

        {isPending && canDecide && !isReadOnly ? (
          <div className="space-y-4 border-t border-border pt-4">
            <Field
              id="approval-comment"
              label={rejectMode ? t("rejectReasonLabel") : t("commentLabel")}
              error={reasonError ?? undefined}
              required={rejectMode}
            >
              <Textarea
                id="approval-comment"
                value={comment}
                onChange={(e) => setComment(e.target.value)}
              />
            </Field>
            <div className="flex flex-wrap items-center gap-2">
              <Button
                disabled={controlsDisabled}
                onClick={() => handleDecision("approve")}
              >
                {t("approveButton")}
              </Button>
              <Button
                variant="danger"
                disabled={controlsDisabled}
                onClick={() => handleDecision("reject")}
              >
                {t("rejectButton")}
              </Button>
              {rejectMode ? (
                <Button
                  variant="ghost"
                  onClick={() => {
                    setRejectMode(false);
                    setReasonError(null);
                  }}
                >
                  {tCommon("cancel")}
                </Button>
              ) : null}
            </div>
          </div>
        ) : null}
      </Card>
    </div>
  );
}
