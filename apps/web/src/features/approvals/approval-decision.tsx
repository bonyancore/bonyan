"use client";

import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { Link, useRouter } from "@/i18n/navigation";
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
import { formatCurrency } from "@/lib/format";
import { useDecideApproval } from "./mutations";
import { sourceHrefForApproval } from "./approvals-queue";
import { getApprovalStatusMeta, getRecordTypeLabel } from "./policy-sentence";
import { useApprovalInstance } from "./queries";

export function ApprovalDecision({ instanceId }: { instanceId: string }) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const { push } = useToast();
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const canDecide = useCan(PERMISSIONS.APPROVAL_DECIDE);
  const isReadOnly = useModuleReadOnly();
  const { resolveUserName } = useUserDirectory();

  const { data: instance, isLoading, isError, error, refetch } = useApprovalInstance(instanceId);
  const decide = useDecideApproval(instanceId);

  const [rejectMode, setRejectMode] = useState(false);
  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const schema = z.object({
    comment: z.string(),
  }).superRefine((data, ctx) => {
    if (rejectMode && !data.comment.trim()) {
      ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("rejectReasonRequired"), path: ["comment"] });
    }
  });

  const {
    register,
    handleSubmit,
    formState: { errors },
    reset,
    getValues,
  } = useForm<{ comment: string }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: { comment: "" },
  });

  if (isLoading) {
    return <Card className="h-56 animate-pulse p-6" />;
  }

  if (isError || !instance) {
    const isForbidden = error instanceof ApiError && error.isForbidden;
    return (
      <InfoBanner
        tone={isForbidden ? "warn" : "danger"}
        action={
          isForbidden ? (
            <Button size="sm" variant="outline" onClick={() => router.back()}>
              {t("backToApprovals")}
            </Button>
          ) : (
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {tCommon("retry")}
            </Button>
          )
        }
      >
        {isForbidden
          ? t("approverForbiddenHint")
          : error
            ? tErrors(resolveErrorKey(error))
            : t("decisionLoadError")}
      </InfoBanner>
    );
  }

  const isPending = instance.status.toLowerCase() === "pending";
  const isSelf = Boolean(userId && instance.requestedBy === userId);
  const isAssignedApprover = Boolean(userId && instance.approverIds.includes(userId));
  const canSubmitDecision =
    isPending && canDecide && isAssignedApprover && !isSelf && !isReadOnly;

  const statusMeta = getApprovalStatusMeta(instance.status, t);

  const readOnlyReason = !isPending
    ? t("alreadyDecidedReason", { status: statusMeta.label })
    : isSelf
      ? t("selfApprovalHint")
      : !isAssignedApprover || !canDecide
        ? t("notApproverReason")
        : null;

  const handleApprove = async () => {
    setConflictBanner(null);
    setActionError(null);
    try {
      await decide.mutateAsync({
        decision: "approve",
        rowVersion: instance.rowVersion,
        comment: getValues("comment").trim() || undefined,
      });
      push(t("approvedSuccess"), "ok");
      setRejectMode(false);
      reset();
      router.back();
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) {
        setConflictBanner(t("conflictRefetched"));
        await refetch();
      } else {
        setActionError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  const handleReject = async (data: { comment: string }) => {
    setConflictBanner(null);
    setActionError(null);
    try {
      await decide.mutateAsync({
        decision: "reject",
        rowVersion: instance.rowVersion,
        comment: data.comment.trim() || undefined,
      });
      push(t("rejectedSuccess"), "ok");
      setRejectMode(false);
      reset();
      router.back();
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) {
        setConflictBanner(t("conflictRefetched"));
        await refetch();
      } else {
        setActionError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  const sourceHref = sourceHrefForApproval(instance.recordType, instance.recordId);

  return (
    <div className="space-y-6">
      <PageHeader
        title={t("decisionTitle")}
        subtitle={`${getRecordTypeLabel(instance.recordType, t)} · ${instance.policyCode} v${instance.policyVersion}`}
        action={
          <div className="flex flex-wrap items-center gap-2">
            {sourceHref ? (
              <Link
                href={sourceHref}
                className="inline-flex h-8 items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover"
              >
                {t("viewSource")}
              </Link>
            ) : null}
            <Button variant="outline" size="sm" onClick={() => router.back()}>
              {t("backToApprovals")}
            </Button>
          </div>
        }
      />

      {conflictBanner ? <InfoBanner tone="warn">{conflictBanner}</InfoBanner> : null}
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {readOnlyReason ? (
        <InfoBanner tone={isSelf ? "warn" : "info"}>{readOnlyReason}</InfoBanner>
      ) : null}

      <Card className="space-y-5 p-6">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <div className="text-overline text-ink-600">{t("recordLabel")}</div>
            <div className="mt-1 font-semibold text-foreground">
              {getRecordTypeLabel(instance.recordType, t)}
            </div>
          </div>
          <div>
            <div className="text-overline text-ink-600">{t("amountLabel")}</div>
            <div className="num mt-1 font-semibold text-foreground">
              {formatCurrency(instance.amount, instance.currency, { locale, numerals })}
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
              <StatusChip tone={statusMeta.tone}>{statusMeta.label}</StatusChip>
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

        {canSubmitDecision ? (
          <div className="space-y-4 border-t border-border pt-4">
            <Field
              id="approval-comment"
              label={rejectMode ? t("rejectReasonLabel") : t("commentLabel")}
              error={errors.comment?.message}
              required={rejectMode}
            >
              <Textarea
                id="approval-comment"
                {...register("comment")}
              />
            </Field>
            <div className="flex flex-wrap items-center gap-2">
              <Button
                disabled={decide.isPending}
                onClick={handleApprove}
              >
                {t("approveButton")}
              </Button>
              <Button
                variant="danger"
                disabled={decide.isPending}
                onClick={() => {
                  if (!rejectMode) {
                    setRejectMode(true);
                    return;
                  }
                  void handleSubmit(handleReject)();
                }}
              >
                {t("rejectButton")}
              </Button>
              {rejectMode ? (
                <Button
                  variant="ghost"
                  onClick={() => {
                    setRejectMode(false);
                    reset();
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
