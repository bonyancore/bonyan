"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { Chip } from "@/components/ui/chip";
import { Field, Input, Select } from "@/components/ui/field";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue } from "@/lib/format";
import {
  type ApprovalInboxItem,
  approveApprovalInstance,
  rejectApprovalInstance,
  listApprovalBacklog,
} from "@/features/approvals/api";
import {
  type ReportingException,
  acknowledgeReportingException,
  dismissReportingException,
  snoozeReportingException,
} from "@/features/reporting/api";
import { markNotificationRead } from "@/features/notifications/api";
import { sourceHrefForNotification } from "@/features/notifications/notification-link";
import type { NotificationDto } from "@/features/notifications/api";
import { getMyWork } from "./api";
import { getFileDownloadUrl } from "@/lib/api/files";
import { useFilesByEntity } from "@/features/files/queries";

type WorkKind = "approval" | "exception" | "notification";

interface WorkItem {
  id: string;
  kind: WorkKind;
  sourceId: string;
  title: string;
  subtitle?: string;
  detail?: string;
  severity?: string;
  state?: string;
  priority?: string;
  projectId?: string | null;
  createdAt?: string;
  href?: string | null;
  rowVersion?: number;
  requester?: string;
  approvers?: string[];
  amount?: number | null;
  policyCode?: string;
  policyVersion?: number;
  activeStepStatus?: string | null;
  waitingHours?: number;
  isOverdue?: boolean;
  exceptionHistory?: string;
  ownerId?: string | null;
  explanation?: string | null;
  dueAt?: string | null;
  recordType?: string;
  recordId?: string;
}

function exceptionSourceHref(item: ReportingException): string | null {
  const type = (item.refType ?? "").toLowerCase();
  if (type.includes("purchase_order")) return `/procurement/purchase-orders/${item.refId}`;
  if (type.includes("supplier_invoice")) return `/procurement/supplier-invoices/${item.refId}`;
  if (type.includes("goods_receipt")) return `/procurement/goods-receipts/${item.refId}`;
  if (type.includes("payment")) return `/procurement/payment-batches/${item.refId}`;
  if (type.includes("project")) return `/projects/${item.refId}`;
  return null;
}

const PAGE_SIZE = 10;

function ApprovalEvidence({ recordType, recordId }: { recordType: string; recordId: string }) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const canViewFiles = useCan(PERMISSIONS.FILE_VIEW);

  const [expanded, setExpanded] = useState(false);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const filesQuery = useFilesByEntity(
    expanded && canViewFiles ? recordType : null,
    expanded && canViewFiles ? recordId : null,
  );

  if (!canViewFiles) return null;

  if (!expanded) {
    return (
      <Button size="sm" variant="ghost" onClick={() => setExpanded(true)}>
        {t("supportingEvidence")}
      </Button>
    );
  }

  if (filesQuery.isLoading) {
    return <p className="text-caption text-muted-foreground">{tCommon("loading")}</p>;
  }
  if (!filesQuery.data || filesQuery.data.length === 0) {
    return <p className="text-caption text-muted-foreground">{t("supportingEvidence")}: —</p>;
  }

  return (
    <div className="space-y-1">
      <p className="text-caption font-medium text-muted-foreground">{t("supportingEvidence")}</p>
      {downloadError ? <InfoBanner tone="danger">{downloadError}</InfoBanner> : null}
      <ul className="space-y-1">
        {filesQuery.data.map((file) => (
          <li key={file.id} className="flex items-center justify-between gap-2">
            <span className="truncate text-caption text-foreground">{file.originalName}</span>
            <Button
              size="sm"
              variant="outline"
              onClick={async () => {
                setDownloadError(null);
                try {
                  const res = await getFileDownloadUrl(file.id);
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
    </div>
  );
}

export function MyWorkView() {
  const t = useTranslations("tasks");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tApprovals = useTranslations("approvals");
  const tReporting = useTranslations("reporting");
  const tNotifications = useTranslations("notifications");
  const locale = useLocale();
  const router = useRouter();
  const qc = useQueryClient();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const canDecide = useCan(PERMISSIONS.APPROVAL_DECIDE);
  const canViewExceptions = useCan(PERMISSIONS.REPORTING_EXCEPTION_VIEW);
  const canAcknowledgeExceptions = useCan(PERMISSIONS.REPORTING_EXCEPTION_ACKNOWLEDGE);
  const canDismissExceptions = useCan(PERMISSIONS.REPORTING_EXCEPTION_DISMISS);
  const canViewApprovalBacklog = useCan(PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW);
  const canViewFiles = useCan(PERMISSIONS.FILE_VIEW);

  const [kindFilter, setKindFilter] = useState<WorkKind | "">( "");
  const [projectFilter, setProjectFilter] = useState("");
  const [stateFilter, setStateFilter] = useState("all");
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");
  const [page, setPage] = useState(1);

  const [actionError, setActionError] = useState<string | null>(null);
  const [rejectingId, setRejectingId] = useState<string | null>(null);
  const [rejectReason, setRejectReason] = useState("");
  const [dismissingId, setDismissingId] = useState<string | null>(null);
  const [dismissReason, setDismissReason] = useState("");
  const [snoozingId, setSnoozingId] = useState<string | null>(null);
  const [snoozeUntil, setSnoozeUntil] = useState("");
  const [snoozeReason, setSnoozeReason] = useState("");

  const workQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "my-work", "all"),
    queryFn: ({ signal }) => getMyWork(signal),
    enabled: Boolean(tenantId),
    staleTime: 30 * 1000,
  });

  const approvalBacklogQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "my-work", "approval-backlog"),
    queryFn: ({ signal }) => listApprovalBacklog(undefined, signal),
    enabled: Boolean(tenantId) && canViewApprovalBacklog,
    staleTime: 30 * 1000,
  });

  const approvalSlaByInstance = useMemo(() => {
    const map = new Map<string, { waitingHours: number; isOverdue: boolean }>();
    for (const row of approvalBacklogQuery.data ?? []) {
      map.set(row.instanceId, { waitingHours: Number(row.waitingHours), isOverdue: row.isOverdue });
    }
    return map;
  }, [approvalBacklogQuery.data]);

  const approvalItems: WorkItem[] = useMemo(
    () =>
      (workQuery.data?.approvals ?? []).map((item: ApprovalInboxItem) => {
        const sla = approvalSlaByInstance.get(item.instanceId);
        return {
          id: `approval:${item.instanceId}`,
          kind: "approval",
          sourceId: item.instanceId,
          title: `${item.recordType.split(".").pop() ?? item.recordType} · ${item.recordId.slice(0, 8)}`,
          subtitle: `${item.currency} ${item.amount}`,
          detail: `${item.recordType} · ${item.recordId}`,
          state: item.status ?? "pending",
          projectId: item.projectId,
          createdAt: item.requestedAt,
          href: `/system/approvals/instances/${item.instanceId}`,
          rowVersion: item.rowVersion,
          requester: item.requestedBy,
          approvers: item.approverIds,
          amount: item.amount,
          policyCode: item.policyCode,
          policyVersion: item.policyVersion,
          activeStepStatus: item.activeStepStatus,
          waitingHours: sla?.waitingHours,
          isOverdue: sla?.isOverdue,
          recordType: item.recordType,
          recordId: item.recordId,
        };
      }),
    [workQuery.data, approvalSlaByInstance],
  );

  const exceptionItems: WorkItem[] = useMemo(
    () =>
      (workQuery.data?.exceptions ?? []).map((item: ReportingException) => ({
        id: `exception:${item.id}`,
        kind: "exception",
        sourceId: item.id,
        title: locale === "ar" ? item.titleAr : item.titleEn,
        subtitle: item.refType,
        detail: `${item.category} · ${item.ruleCode} · ${item.refType} · ${item.refId}`,
        severity: item.severity,
        state: item.state,
        projectId: item.projectId,
        createdAt: item.firstSeenAt,
        href: exceptionSourceHref(item),
        rowVersion: item.rowVersion,
        amount: item.measureAmount,
        ownerId: item.ownerId,
        explanation: item.explanation,
        dueAt: item.dueAt,
        exceptionHistory: [
          item.acknowledgedBy
            ? `acknowledged by ${item.acknowledgedBy}${item.acknowledgedAt ? ` at ${formatDateValue(item.acknowledgedAt, { locale })}` : ""}`
            : null,
          item.dismissedBy
            ? `dismissed by ${item.dismissedBy}${item.dismissedReason ? `: ${item.dismissedReason}` : ""}`
            : null,
          item.resolvedAt
            ? `resolved${item.resolvedReason ? `: ${item.resolvedReason}` : ""} at ${formatDateValue(item.resolvedAt, { locale })}`
            : null,
          item.snoozedUntil ? `snoozed until ${item.snoozedUntil}` : null,
        ]
          .filter(Boolean)
          .join(" · ") || undefined,
      })),
    [workQuery.data, locale],
  );

  const notificationItems: WorkItem[] = useMemo(
    () =>
      (workQuery.data?.notifications ?? []).map((item: NotificationDto) => ({
        id: `notification:${item.id}`,
        kind: "notification",
        sourceId: item.id,
        title: item.title || item.id,
        subtitle: item.category ?? undefined,
        detail: item.body ?? undefined,
        state: item.isRead ? "read" : "unread",
        priority: item.priority,
        projectId: item.projectId,
        createdAt: item.createdAt,
        href: sourceHrefForNotification(item),
      })),
    [workQuery.data],
  );

  const projectIds = useMemo(() => {
    const ids = new Set<string>();
    for (const item of [...approvalItems, ...exceptionItems, ...notificationItems]) {
      if (item.projectId) ids.add(item.projectId);
    }
    return Array.from(ids);
  }, [approvalItems, exceptionItems, notificationItems]);

  const filteredItems = useMemo(() => {
    return [...approvalItems, ...exceptionItems, ...notificationItems].filter((item) => {
      if (kindFilter && item.kind !== kindFilter) return false;
      if (projectFilter && item.projectId !== projectFilter) return false;
      if (stateFilter !== "all" && item.state !== stateFilter) return false;
      if (fromDate && item.createdAt && new Date(item.createdAt) < new Date(`${fromDate}T00:00:00`)) return false;
      if (toDate && item.createdAt && new Date(item.createdAt) > new Date(`${toDate}T23:59:59`)) return false;
      return true;
    });
  }, [approvalItems, exceptionItems, notificationItems, kindFilter, projectFilter, stateFilter, fromDate, toDate]);

  const totalPages = Math.max(1, Math.ceil(filteredItems.length / PAGE_SIZE));
  const currentPage = Math.min(page, totalPages);
  const pagedItems = filteredItems.slice(
    (currentPage - 1) * PAGE_SIZE,
    currentPage * PAGE_SIZE,
  );

  const isLoading = workQuery.isLoading;
  const hasError = workQuery.isError;
  const isEmpty = filteredItems.length === 0 && !isLoading && !hasError;

  const invalidateMyWork = () => {
    void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "my-work", "all") });
    void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "notifications") });
  };

  const approveMutation = useMutation({
    mutationFn: (item: WorkItem) =>
      approveApprovalInstance(item.sourceId, item.rowVersion ?? 0, { comment: null }),
    onSuccess: () => {
      setActionError(null);
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rejectMutation = useMutation({
    mutationFn: ({ item, reason }: { item: WorkItem; reason: string | null }) =>
      rejectApprovalInstance(item.sourceId, item.rowVersion ?? 0, { comment: reason }),
    onSuccess: () => {
      setActionError(null);
      setRejectingId(null);
      setRejectReason("");
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const acknowledgeMutation = useMutation({
    mutationFn: (item: WorkItem) =>
      acknowledgeReportingException(item.sourceId, item.rowVersion ?? 0),
    onSuccess: () => {
      setActionError(null);
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const dismissMutation = useMutation({
    mutationFn: ({ item, reason }: { item: WorkItem; reason: string | null }) =>
      dismissReportingException(item.sourceId, item.rowVersion ?? 0, reason ?? undefined),
    onSuccess: () => {
      setActionError(null);
      setDismissingId(null);
      setDismissReason("");
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const snoozeMutation = useMutation({
    mutationFn: ({ item, until, reason }: { item: WorkItem; until: string; reason: string | null }) =>
      snoozeReportingException(item.sourceId, item.rowVersion ?? 0, until, reason ?? undefined),
    onSuccess: () => {
      setActionError(null);
      setSnoozingId(null);
      setSnoozeReason("");
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const markReadMutation = useMutation({
    mutationFn: (id: string) => markNotificationRead(id),
    onSuccess: () => {
      setActionError(null);
      invalidateMyWork();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const busy =
    approveMutation.isPending ||
    rejectMutation.isPending ||
    acknowledgeMutation.isPending ||
    dismissMutation.isPending ||
    snoozeMutation.isPending ||
    markReadMutation.isPending;

  return (
    <div className="space-y-4">
      <div className="grid gap-3 rounded-lg border border-border bg-card p-4 md:grid-cols-5">
        <Field label={t("typeFilter")}>
          <Select
            value={kindFilter}
            onChange={(e) => {
              setKindFilter(e.target.value as WorkKind | "");
              setPage(1);
            }}
          >
            <option value="">{tCommon("all")}</option>
            {canDecide ? <option value="approval">{t("approvals")}</option> : null}
            {canViewExceptions ? <option value="exception">{t("exceptions")}</option> : null}
            <option value="notification">{t("notifications")}</option>
          </Select>
        </Field>
        <Field label={t("projectFilter")}>
          <Select
            value={projectFilter}
            onChange={(e) => {
              setProjectFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="">{tCommon("all")}</option>
            {projectIds.map((id) => (
              <option key={id} value={id}>
                {id}
              </option>
            ))}
          </Select>
        </Field>
        <Field label={t("stateFilter")}>
          <Select
            value={stateFilter}
            onChange={(e) => {
              setStateFilter(e.target.value);
              setPage(1);
            }}
          >
            <option value="all">{tCommon("all")}</option>
            <option value="pending">{t("pending")}</option>
            <option value="open">{t("open")}</option>
            <option value="unread">{t("unread")}</option>
            <option value="read">{t("read")}</option>
            <option value="acknowledged">{t("acknowledged")}</option>
            <option value="dismissed">{t("dismissed")}</option>
          </Select>
        </Field>
        <Field label={t("fromDate")}>
          <Input
            type="date"
            value={fromDate}
            onChange={(e) => {
              setFromDate(e.target.value);
              setPage(1);
            }}
          />
        </Field>
        <Field label={t("toDate")}>
          <Input
            type="date"
            value={toDate}
            onChange={(e) => {
              setToDate(e.target.value);
              setPage(1);
            }}
          />
        </Field>
      </div>

      {hasError ? (
        <InfoBanner tone="danger">
          {tErrors(resolveErrorKey(workQuery.error))}
        </InfoBanner>
      ) : null}

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <div aria-live="polite" className="sr-only">
        {busy ? tCommon("loading") : ""}
      </div>

      {isLoading ? (
        <div className="space-y-2">
          {Array.from({ length: 4 }).map((_, idx) => (
            <Card key={idx} className="h-16 animate-pulse bg-card p-4" />
          ))}
        </div>
      ) : isEmpty ? (
        <EmptyState title={t("emptyTitle")} description={t("emptyBody")} />
      ) : (
        <>
          <p className="text-caption text-muted-foreground">{t("loadedSourceNote")}</p>
          <div className="space-y-2">
            {pagedItems.map((item) => (
              <Card key={item.id} className="space-y-3 p-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <Chip tone="neutral" marker={false}>
                        {item.kind}
                      </Chip>
                      {item.severity ? (
                        <Chip
                          tone={
                            item.severity === "critical"
                              ? "danger"
                              : item.severity === "high"
                                ? "warn"
                                : "neutral"
                          }
                          marker={false}
                        >
                          {item.severity}
                        </Chip>
                      ) : null}
                      {item.state ? (
                        <Chip tone="neutral" marker={false}>
                          {item.state}
                        </Chip>
                      ) : null}
                      {item.priority && item.priority !== "normal" ? (
                        <Chip tone="warn" marker={false}>
                          {item.priority}
                        </Chip>
                      ) : null}
                    </div>
                    <p className="truncate text-ui font-medium text-foreground">{item.title}</p>
                    {item.subtitle ? (
                      <p className="truncate text-caption text-muted-foreground">{item.subtitle}</p>
                    ) : null}
                    {item.detail ? (
                      <p className="truncate text-caption text-muted-foreground">{item.detail}</p>
                    ) : null}
                    {item.requester ? (
                      <p className="text-caption text-muted-foreground">
                        {tApprovals("requesterLabel")}: {item.requester}
                      </p>
                    ) : null}
                    {item.approvers && item.approvers.length > 0 ? (
                      <p className="text-caption text-muted-foreground">
                        {tApprovals("approversLabel")}: {item.approvers.length}
                      </p>
                    ) : null}
                    {item.amount !== undefined && item.amount !== null ? (
                      <p className="text-caption text-muted-foreground">
                        Amount: {item.amount}
                      </p>
                    ) : null}
                    {item.policyCode ? (
                      <p className="text-caption text-muted-foreground">
                        {tApprovals("policyLabel")}: {item.policyCode}
                        {item.policyVersion ? ` v${item.policyVersion}` : ""}
                      </p>
                    ) : null}
                    {item.activeStepStatus ? (
                      <p className="text-caption text-muted-foreground">
                        {tApprovals("requestedDecisionLabel")}: {item.activeStepStatus}
                      </p>
                    ) : null}
                    {item.waitingHours !== undefined ? (
                      <p className="text-caption text-muted-foreground">
                        {tApprovals("waitingHours", { hours: item.waitingHours })}
                        {item.isOverdue ? ` (${tApprovals("overdue")})` : ""}
                      </p>
                    ) : null}
                    {item.ownerId ? (
                      <p className="text-caption text-muted-foreground">
                        {tReporting("ownerLabel")}: {item.ownerId}
                      </p>
                    ) : null}
                    {item.explanation ? (
                      <p className="text-caption text-muted-foreground">
                        {tReporting("explanationLabel")}: {item.explanation}
                      </p>
                    ) : null}
                    {item.dueAt ? (
                      <p className="text-caption text-muted-foreground">
                        {tReporting("dueDateLabel")}: {formatDateValue(item.dueAt, { locale })}
                      </p>
                    ) : null}
                    {item.exceptionHistory ? (
                      <p className="text-caption text-muted-foreground">
                        {tReporting("history")}: {item.exceptionHistory}
                      </p>
                    ) : null}
                    {item.kind === "approval" && canViewFiles && item.recordType && item.recordId ? (
                      <ApprovalEvidence recordType={item.recordType} recordId={item.recordId} />
                    ) : null}
                    {item.createdAt ? (
                      <p className="text-caption text-muted-foreground">
                        {formatDateValue(item.createdAt, { locale })}
                      </p>
                    ) : null}
                  </div>
                  <div className="flex shrink-0 flex-wrap gap-2">
                    {item.href ? (
                      <Button size="sm" variant="outline" onClick={() => router.push(item.href!)}>
                        {tCommon("open")}
                      </Button>
                    ) : null}
                    {item.kind === "approval" && canDecide ? (
                      <>
                        <Button
                          size="sm"
                          disabled={busy || item.rowVersion === undefined}
                          title={busy ? tCommon("loading") : undefined}
                          onClick={() => approveMutation.mutate(item)}
                        >
                          {tApprovals("approveButton")}
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={busy || item.rowVersion === undefined}
                          onClick={() => {
                            setRejectingId(item.id);
                            setRejectReason("");
                          }}
                        >
                          {tApprovals("rejectButton")}
                        </Button>
                      </>
                    ) : null}
                    {item.kind === "exception" && canAcknowledgeExceptions ? (
                      <>
                        {item.state !== "acknowledged" && item.state !== "dismissed" ? (
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={busy}
                            onClick={() => acknowledgeMutation.mutate(item)}
                          >
                            {tReporting("acknowledge")}
                          </Button>
                        ) : null}
                        {item.state !== "dismissed" && item.state !== "snoozed" ? (
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={busy}
                            onClick={() => {
                              setSnoozingId(item.id);
                              const d = new Date(Date.now() + 7 * 86400000);
                              setSnoozeUntil(d.toISOString().slice(0, 10));
                              setSnoozeReason("");
                            }}
                          >
                            {tReporting("snooze")}
                          </Button>
                        ) : null}
                      </>
                    ) : null}
                    {item.kind === "exception" && canDismissExceptions && item.state !== "dismissed" ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => {
                          setDismissingId(item.id);
                          setDismissReason("");
                        }}
                      >
                        {tReporting("dismiss")}
                      </Button>
                    ) : null}
                    {item.kind === "notification" && item.state === "unread" ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => markReadMutation.mutate(item.sourceId)}
                      >
                        {tNotifications("markRead")}
                      </Button>
                    ) : null}
                  </div>
                </div>

                {rejectingId === item.id ? (
                  <div className="space-y-2 rounded-md border border-border p-3">
                    <label className="block text-caption text-muted-foreground">
                      {tApprovals("rejectReasonLabel")}
                      <textarea
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={rejectReason}
                        onChange={(e) => setRejectReason(e.target.value)}
                      />
                    </label>
                    <div className="flex gap-2">
                      <Button
                        size="sm"
                        disabled={busy || !rejectReason.trim()}
                        onClick={() =>
                          rejectMutation.mutate({ item, reason: rejectReason.trim() })
                        }
                      >
                        {tCommon("confirm")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => setRejectingId(null)}
                      >
                        {tCommon("cancel")}
                      </Button>
                    </div>
                  </div>
                ) : null}

                {dismissingId === item.id ? (
                  <div className="space-y-2 rounded-md border border-border p-3">
                    <label className="block text-caption text-muted-foreground">
                      {tReporting("dismissReason")}
                      <input
                        type="text"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={dismissReason}
                        onChange={(e) => setDismissReason(e.target.value)}
                      />
                    </label>
                    <div className="flex gap-2">
                      <Button
                        size="sm"
                        disabled={busy}
                        onClick={() =>
                          dismissMutation.mutate({ item, reason: dismissReason || null })
                        }
                      >
                        {tCommon("confirm")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => setDismissingId(null)}
                      >
                        {tCommon("cancel")}
                      </Button>
                    </div>
                  </div>
                ) : null}

                {snoozingId === item.id ? (
                  <div className="space-y-2 rounded-md border border-border p-3">
                    <label className="block text-caption text-muted-foreground">
                      {tReporting("snoozeUntil")}
                      <input
                        type="date"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={snoozeUntil}
                        onChange={(e) => setSnoozeUntil(e.target.value)}
                      />
                    </label>
                    <label className="block text-caption text-muted-foreground">
                      {tReporting("snoozeReason")}
                      <input
                        type="text"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={snoozeReason}
                        onChange={(e) => setSnoozeReason(e.target.value)}
                      />
                    </label>
                    <div className="flex gap-2">
                      <Button
                        size="sm"
                        disabled={busy || !snoozeUntil}
                        onClick={() =>
                          snoozeMutation.mutate({
                            item,
                            until: snoozeUntil,
                            reason: snoozeReason || null,
                          })
                        }
                      >
                        {tCommon("confirm")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => setSnoozingId(null)}
                      >
                        {tCommon("cancel")}
                      </Button>
                    </div>
                  </div>
                ) : null}
              </Card>
            ))}
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-caption text-muted-foreground">
              {filteredItems.length} {tCommon("items")}
            </p>
            <div className="flex items-center gap-2">
              <Button
                size="sm"
                variant="outline"
                disabled={currentPage <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                {tCommon("previous")}
              </Button>
              <span className="text-caption text-muted-foreground">
                {currentPage} / {totalPages}
              </span>
              <Button
                size="sm"
                variant="outline"
                disabled={currentPage >= totalPages}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              >
                {tCommon("next")}
              </Button>
            </div>
          </div>
        </>
      )}
    </div>
  );
}
