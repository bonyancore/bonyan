"use client";

import { useState } from "react";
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
import { formatCurrency, formatDateValue } from "@/lib/format";
import { useDecideApproval } from "./mutations";
import { sourceHrefForApproval } from "./approvals-queue";
import { getApprovalStatusMeta, getRecordTypeLabel } from "./policy-sentence";
import { useApprovalDecisions, useApprovalInstance } from "./queries";
import { getFileDownloadUrl } from "@/lib/api/files";
import { useFilesByEntity } from "@/features/files/queries";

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
  const canViewFiles = useCan(PERMISSIONS.FILE_VIEW);
  const isReadOnly = useModuleReadOnly();
  const { resolveUserName } = useUserDirectory();

  const { data: instance, isLoading, isError, error, refetch } = useApprovalInstance(instanceId);
  const decisions = useApprovalDecisions(instanceId)?.data;
  const decide = useDecideApproval(instanceId);

  const filesQuery = useFilesByEntity(
    canViewFiles && instance ? instance.recordType : null,
    canViewFiles && instance ? instance.recordId : null,
  );

  const [comment, setComment] = useState("");
  const [rejectMode, setRejectMode] = useState(false);
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [downloadError, setDownloadError] = useState<string | null>(null);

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

        {decisions && decisions.length > 0 ? (
          <div className="border-t border-border pt-4">
            <div className="text-overline text-ink-600">{t("decisionHistoryLabel")}</div>
            <ul className="mt-2 space-y-2">
              {(decisions ?? []).map((d) => (
                <li key={d.id} className="text-caption text-muted-foreground">
                  <span className="font-medium text-foreground">{d.action}</span>
                  {" · "}
                  {resolveUserName(d.actorId)}
                  {" · "}
                  {formatDateValue(d.decidedAt, { locale, numerals })}
                  {d.comment ? ` — ${d.comment}` : ""}
                </li>
              ))}
            </ul>
          </div>
        ) : null}

        {canSubmitDecision ? (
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
                disabled={decide.isPending}
                onClick={() => handleDecision("approve")}
              >
                {t("approveButton")}
              </Button>
              <Button
                variant="danger"
                disabled={decide.isPending}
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

      {canViewFiles ? (
        <Card className="space-y-3 p-6">
          <div className="text-overline text-ink-600">{t("supportingEvidence")}</div>
          {downloadError ? <InfoBanner tone="danger">{downloadError}</InfoBanner> : null}
          {filesQuery.isLoading ? (
            <Card className="h-12 animate-pulse" />
          ) : filesQuery.data && filesQuery.data.length > 0 ? (
            <ul className="space-y-2">
              {filesQuery.data.map((f) => (
                <li key={f.id} className="flex items-center justify-between gap-2">
                  <span className="truncate text-ui text-foreground">{f.originalName}</span>
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={async () => {
                      setDownloadError(null);
                      try {
                        const res = await getFileDownloadUrl(f.id);
                        window.open(res.url, "_blank", "noopener,noreferrer");
                      } catch (err) {
                        setDownloadError(tErrors(resolveErrorKey(err)));
                      }
                    }}
                  >
                    {tCommon("download")}
                  </Button>
                </li>
              ))}
            </ul>
          ) : (
            <p className="text-caption text-muted-foreground">{t("noSupportingEvidence")}</p>
          )}
        </Card>
      ) : null}
    </div>
  );
}
