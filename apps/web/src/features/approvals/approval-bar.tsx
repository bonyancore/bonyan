"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQueryClient } from "@tanstack/react-query";
import { Link } from "@/i18n/navigation";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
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
import { formatDateValue } from "@/lib/format";
import { useDecideApproval } from "./mutations";
import { getApprovalStatusMeta } from "./policy-sentence";
import { useApprovalDecisions, useApprovalInstance } from "./queries";

export interface ApprovalBarProps {
  instanceId: string;
  onDecided?: () => void;
}

export function ApprovalBar({ instanceId, onDecided }: ApprovalBarProps) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const qc = useQueryClient();
  const { push } = useToast();
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const canDecide = useCan(PERMISSIONS.APPROVAL_DECIDE);
  const isReadOnly = useModuleReadOnly();
  const { resolveUserName } = useUserDirectory();

  const { data: instance, isLoading, isError, refetch } = useApprovalInstance(instanceId);
  const decisions = useApprovalDecisions(instanceId)?.data ?? [];
  const decide = useDecideApproval(instanceId);

  const [comment, setComment] = useState("");
  const [rejectMode, setRejectMode] = useState(false);
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  if (isLoading) {
    return <Card className="h-20 animate-pulse p-4" />;
  }

  if (isError || !instance) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-2 p-4">
        <span className="text-caption text-muted-foreground">{t("decisionLoadError")}</span>
        <Link
          href={`/system/approvals/instances/${instanceId}`}
          className="text-caption font-medium text-primary hover:underline"
        >
          {t("viewApproval")}
        </Link>
      </Card>
    );
  }

  const isPending = instance.status.toLowerCase() === "pending";
  const isSelf = Boolean(userId && instance.requestedBy === userId);
  const isAssignedApprover = Boolean(userId && instance.approverIds.includes(userId));
  const canSubmitDecision =
    isPending && canDecide && isAssignedApprover && !isSelf && !isReadOnly;
  const statusMeta = getApprovalStatusMeta(instance.status, t);

  const approverNames = instance.approverIds.map((id) => resolveUserName(id)).join(", ");

  const handleDecision = async (decision: "approve" | "reject") => {
    setReasonError(null);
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
      await qc.invalidateQueries();
      onDecided?.();
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) {
        setActionError(t("conflictRefetched"));
        await refetch();
      } else {
        setActionError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  return (
    <Card className="space-y-3 border-s-4 border-purple-600 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <Overline>{t("decisionTitle")}</Overline>
          <StatusChip tone={statusMeta.tone}>{statusMeta.label}</StatusChip>
          <span className="num text-caption text-muted-foreground">
            {instance.policyCode} v{instance.policyVersion}
          </span>
        </div>
        <Link
          href={`/system/approvals/instances/${instanceId}`}
          className="text-caption font-medium text-primary hover:underline"
        >
          {t("viewApproval")}
        </Link>
      </div>

      {isPending && approverNames ? (
        <p className="text-caption text-muted-foreground">
          {t("waitingForApprover", { name: approverNames })}
        </p>
      ) : null}

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      {canSubmitDecision ? (
        <div className="space-y-3">
          {rejectMode ? (
            <Field
              id={`approval-bar-reason-${instanceId}`}
              label={t("rejectReasonLabel")}
              error={reasonError ?? undefined}
            >
              <Textarea
                id={`approval-bar-reason-${instanceId}`}
                value={comment}
                onChange={(e) => {
                  setComment(e.target.value);
                  if (reasonError) setReasonError(null);
                }}
              />
            </Field>
          ) : null}
          <div className="flex flex-wrap items-center gap-2">
            <Button
              size="sm"
              disabled={decide.isPending}
              onClick={() => void handleDecision("approve")}
            >
              {t("approve")}
            </Button>
            <Button
              size="sm"
              variant="danger"
              disabled={decide.isPending}
              onClick={() => void handleDecision("reject")}
            >
              {t("reject")}
            </Button>
            {rejectMode ? (
              <Button
                size="sm"
                variant="ghost"
                disabled={decide.isPending}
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
      ) : isPending && isSelf ? (
        <p className="text-caption text-muted-foreground">{t("selfApprovalHint")}</p>
      ) : null}

      {decisions.length > 0 ? (
        <ul className="space-y-1 border-t border-border pt-2 text-caption text-muted-foreground">
          {decisions.slice(-3).map((d) => (
            <li key={d.id}>
              <span className="font-medium text-foreground">{d.action}</span>
              {" · "}
              {resolveUserName(d.actorId)}
              {" · "}
              <span className="num">{formatDateValue(d.decidedAt, { locale, numerals })}</span>
              {d.comment ? ` — ${d.comment}` : ""}
            </li>
          ))}
        </ul>
      ) : null}
    </Card>
  );
}
