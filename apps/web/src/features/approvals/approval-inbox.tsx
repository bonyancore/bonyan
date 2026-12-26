"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useToast } from "@/components/ui/toast";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { approveApprovalInstance, listApprovalInbox, rejectApprovalInstance } from "./api";
import type { ApprovalInboxItem } from "./api";
import { sourceHrefForApproval } from "./approvals-queue";

export function ApprovalInbox() {
  const [now] = useState(() => Date.now());
  const t = useTranslations("approvals");
  const tNav = useTranslations("nav");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const canView = useCan(PERMISSIONS.APPROVAL_DECIDE);
  const { push } = useToast();
  const [recordTypeFilter, setRecordTypeFilter] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [rejectTarget, setRejectTarget] = useState<ApprovalInboxItem | null>(null);
  const [rejectComment, setRejectComment] = useState("");

  const approveMutation = useMutation({
    mutationFn: (row: ApprovalInboxItem) =>
      approveApprovalInstance(row.instanceId, row.rowVersion, { comment: null }),
    onSuccess: () => {
      setActionError(null);
      push(t("approve"), "ok");
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rejectMutation = useMutation({
    mutationFn: (row: ApprovalInboxItem) =>
      rejectApprovalInstance(row.instanceId, row.rowVersion, { comment: rejectComment.trim() }),
    onSuccess: () => {
      setRejectTarget(null);
      setRejectComment("");
      setActionError(null);
      push(t("reject"), "ok");
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-inbox"),
    queryFn: ({ signal }) => listApprovalInbox(signal),
    enabled: Boolean(tenantId) && canView,
    staleTime: 30 * 1000,
  });

  const allRows: ApprovalInboxItem[] = useMemo(() => data ?? [], [data]);
  const recordTypes = useMemo(
    () => Array.from(new Set(allRows.map((r) => r.recordType))),
    [allRows],
  );
  const rows = useMemo(() => {
    return allRows.filter((r) => {
      if (recordTypeFilter && r.recordType !== recordTypeFilter) return false;
      return true;
    });
  }, [allRows, recordTypeFilter]);

  if (!canView) {
    return null;
  }

  const formatNumber = (value: number | null) =>
    value == null
      ? "—"
      : new Intl.NumberFormat(locale, {
          minimumFractionDigits: 0,
          maximumFractionDigits: 2,
          numberingSystem: numerals === "arabic" ? "arab" : "latn",
        }).format(value);

  const waitingHours = (requestedAt: string) =>
    Math.max(0, (now - new Date(requestedAt).getTime()) / 3600000);

  return (
    <section className="space-y-3" aria-labelledby="approval-inbox-heading">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="approval-inbox-heading" className="text-overline font-semibold text-ink-600">
          {t("inboxTitle")}
        </h2>
        {allRows.length > 0 ? (
          <Select
            className="h-8 w-48"
            value={recordTypeFilter}
            onChange={(e) => setRecordTypeFilter(e.target.value)}
            aria-label={t("filterRecordType")}
          >
            <option value="">{t("allRecordTypes")}</option>
            {recordTypes.map((rt) => (
              <option key={rt} value={rt}>
                {rt.split(".").pop() ?? rt}
              </option>
            ))}
          </Select>
        ) : null}
      </div>
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {isLoading ? (
        <div className="space-y-2">
          {Array.from({ length: 3 }).map((_, idx) => (
            <Card key={idx} className="h-16 animate-pulse bg-card p-4" />
          ))}
        </div>
      ) : isError ? (
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {tCommon("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : rows.length === 0 ? (
        <EmptyState
          title={t("queueEmpty")}
          nextStep={{ label: tNav("procurement"), href: "/procurement/purchase-orders" }}
        />
      ) : (
        <div className="space-y-2">
          {rows.map((row) => (
            <Card key={row.instanceId} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <div className="flex flex-wrap items-center gap-2">
                  <p className="truncate text-ui font-medium text-foreground">
                    {row.recordType.split(".").pop() ?? row.recordType} · {row.recordId.slice(0, 8)}
                  </p>
                </div>
                <p className="text-caption text-muted-foreground">
                  {formatNumber(Number(row.amount))} {row.currency}
                  {" · "}
                  {t("waitingHours", { hours: Math.round(waitingHours(row.requestedAt)) })}
                </p>
              </div>
              <div className="flex shrink-0 flex-wrap items-center gap-2">
                <Button
                  size="sm"
                  disabled={approveMutation.isPending}
                  onClick={() => approveMutation.mutate(row)}
                >
                  {t("approve")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setRejectComment("");
                    setRejectTarget(row);
                  }}
                >
                  {t("reject")}
                </Button>
                {sourceHrefForApproval(row.recordType, row.recordId) ? (
                  <Link
                    href={sourceHrefForApproval(row.recordType, row.recordId)!}
                    className="text-caption font-medium text-muted-foreground underline-offset-2 hover:text-foreground hover:underline"
                  >
                    {t("viewSource")}
                  </Link>
                ) : null}
                <Link
                  href={`/system/approvals/instances/${row.instanceId}`}
                  className="text-ui font-medium text-primary underline-offset-2 hover:underline"
                >
                  {t("viewApproval")}
                </Link>
              </div>
            </Card>
          ))}
        </div>
      )}

      <ConfirmDialog
        open={Boolean(rejectTarget)}
        onOpenChange={(open) => !open && setRejectTarget(null)}
        title={t("reject")}
        confirmLabel={t("reject")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={rejectMutation.isPending}
        disabled={!rejectComment.trim()}
        onConfirm={() => rejectTarget && rejectMutation.mutate(rejectTarget)}
      >
        <Field id="inbox-reject-reason" label={t("reject")} required>
          <Textarea
            id="inbox-reject-reason"
            value={rejectComment}
            onChange={(e) => setRejectComment(e.target.value)}
          />
        </Field>
      </ConfirmDialog>
    </section>
  );
}
