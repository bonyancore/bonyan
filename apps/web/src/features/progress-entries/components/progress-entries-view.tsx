"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { CheckCircle2, Gauge, Plus, XCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectSchedule } from "@/features/schedule/queries";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue, formatNumber } from "@/lib/format";
import type { ProgressEntry } from "../api";
import {
  useBulkVerifyProgressEntries,
  useCorrectProgressEntry,
  useCreateProgressEntry,
  useProgressEntries,
  useProgressVerificationQueue,
  useRejectProgressEntry,
  useVerifyProgressEntry,
} from "../queries";

type Tab = "entries" | "queue";

function progressTone(status: string): "neutral" | "info" | "ok" | "danger" {
  switch (status) {
    case "verified":
      return "ok";
    case "rejected":
      return "danger";
    default:
      return "info";
  }
}

export function ProgressEntriesView() {
  const t = useTranslations("progressEntries");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.PLANNING_PROGRESS_VIEW);
  const canCreate = useCan(PERMISSIONS.PLANNING_PROGRESS_CREATE);
  const canVerify = useCan(PERMISSIONS.PLANNING_PROGRESS_VERIFY);
  const canViewSchedule = useCan(PERMISSIONS.PLANNING_SCHEDULE_VIEW);

  const [tab, setTab] = useState<Tab>("entries");
  const [activityId, setActivityId] = useState("");
  const [entryDate, setEntryDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [quantityDone, setQuantityDone] = useState("");
  const [unitCode, setUnitCode] = useState("");
  const [verifyTarget, setVerifyTarget] = useState<ProgressEntry | null>(null);
  const [verifiedQty, setVerifiedQty] = useState("");
  const [rejectTarget, setRejectTarget] = useState<ProgressEntry | null>(null);
  const [rejectReason, setRejectReason] = useState("");
  const [correctTarget, setCorrectTarget] = useState<ProgressEntry | null>(null);
  const [correctDate, setCorrectDate] = useState("");
  const [correctQty, setCorrectQty] = useState("");
  const [correctUnit, setCorrectUnit] = useState("");
  const [correctReason, setCorrectReason] = useState("");
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [actionError, setActionError] = useState<string | null>(null);

  const entriesQuery = useProgressEntries(activeProjectId ?? undefined);
  const queueQuery = useProgressVerificationQueue(
    activeProjectId ?? undefined,
    canVerify,
  );
  const scheduleQuery = useProjectSchedule(
    activeProjectId ?? undefined,
    Boolean(canCreate && canViewSchedule),
  );
  const createMutation = useCreateProgressEntry(activeProjectId ?? undefined);
  const verifyMutation = useVerifyProgressEntry(activeProjectId ?? undefined);
  const rejectMutation = useRejectProgressEntry(activeProjectId ?? undefined);
  const bulkVerifyMutation = useBulkVerifyProgressEntries(activeProjectId ?? undefined);
  const correctMutation = useCorrectProgressEntry(activeProjectId ?? undefined);

  const activityLabels = useMemo(() => {
    const map = new Map<string, string>();
    for (const act of scheduleQuery.data?.activities ?? []) {
      const label = locale === "ar" ? act.nameAr ?? act.nameEn : act.nameEn ?? act.nameAr;
      map.set(act.id, `${act.activityCode}${label ? ` — ${label}` : ""}`);
    }
    return map;
  }, [scheduleQuery.data, locale]);

  if (!canView) {
    return (
      <>
        <SiteNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <SiteNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<Gauge className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const rows = tab === "queue" ? queueQuery.data ?? [] : entriesQuery.data ?? [];
  const activeQuery = tab === "queue" ? queueQuery : entriesQuery;

  return (
    <>
      <SiteNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <div className="flex gap-2 border-b border-border">
          <button
            type="button"
            onClick={() => setTab("entries")}
            className={`px-3 py-2 text-ui ${tab === "entries" ? "border-b-2 border-primary text-foreground" : "text-muted-foreground"}`}
          >
            {t("tabEntries")}
          </button>
          {canVerify ? (
            <button
              type="button"
              onClick={() => setTab("queue")}
              className={`px-3 py-2 text-ui ${tab === "queue" ? "border-b-2 border-primary text-foreground" : "text-muted-foreground"}`}
            >
              {t("tabQueue")} ({(queueQuery.data ?? []).length})
            </button>
          ) : null}
        </div>

        {canCreate && tab === "entries" ? (
          <Card className="space-y-3 p-4">
            <Overline>{t("recordProgress")}</Overline>
            <div className="grid gap-3 sm:grid-cols-4">
              <Field id="pe-activity" label={t("activity")}>
                <Select
                  id="pe-activity"
                  value={activityId}
                  onChange={(e) => {
                    const id = e.target.value;
                    setActivityId(id);
                    const act = scheduleQuery.data?.activities.find((a) => a.id === id);
                    if (act?.unitCode) setUnitCode(act.unitCode);
                  }}
                >
                  <option value="">{t("selectActivity")}</option>
                  {(scheduleQuery.data?.activities ?? []).map((act) => (
                    <option key={act.id} value={act.id}>
                      {activityLabels.get(act.id) ?? act.activityCode}
                    </option>
                  ))}
                </Select>
              </Field>
              <Field id="pe-date" label={t("entryDate")}>
                <Input
                  id="pe-date"
                  type="date"
                  value={entryDate}
                  onChange={(e) => setEntryDate(e.target.value)}
                />
              </Field>
              <Field id="pe-qty" label={t("quantityDone")}>
                <Input
                  id="pe-qty"
                  type="number"
                  step="any"
                  min="0"
                  value={quantityDone}
                  onChange={(e) => setQuantityDone(e.target.value)}
                />
              </Field>
              <Field id="pe-unit" label={t("unitCode")}>
                <Input
                  id="pe-unit"
                  value={unitCode}
                  onChange={(e) => setUnitCode(e.target.value)}
                />
              </Field>
            </div>
            <div className="flex justify-end">
              <Button
                size="sm"
                disabled={!activityId || !entryDate || createMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  createMutation.mutate(
                    {
                      activityId,
                      entryDate,
                      quantityDone: quantityDone ? Number(quantityDone) : null,
                      unitCode: unitCode.trim() || null,
                    },
                    {
                      onSuccess: () => {
                        setQuantityDone("");
                        push(t("createdOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                <Plus className="h-4 w-4" aria-hidden />
                {t("submitProgress")}
              </Button>
            </div>
          </Card>
        ) : null}

        {verifyTarget ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("verifyEntry", { entryNo: verifyTarget.entryNo })}</Overline>
            <div className="flex flex-wrap items-end gap-3">
              <Field id="pe-verified-qty" label={t("verifiedQty")}>
                <Input
                  id="pe-verified-qty"
                  type="number"
                  step="any"
                  min="0"
                  value={verifiedQty}
                  onChange={(e) => setVerifiedQty(e.target.value)}
                />
              </Field>
              <Button
                size="sm"
                disabled={verifyMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  verifyMutation.mutate(
                    {
                      id: verifyTarget.id,
                      verifiedQty: verifiedQty ? Number(verifiedQty) : null,
                      ifMatch: `"${verifyTarget.rowVersion}"`,
                    },
                    {
                      onSuccess: () => {
                        setVerifyTarget(null);
                        push(t("verifiedOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("confirmVerify")}
              </Button>
              <Button size="sm" variant="ghost" onClick={() => setVerifyTarget(null)}>
                {t("cancel")}
              </Button>
            </div>
          </Card>
        ) : null}

        {rejectTarget ? (
          <Card className="space-y-3 border-s-4 border-danger-700 p-4">
            <Overline>{t("rejectEntry", { entryNo: rejectTarget.entryNo })}</Overline>
            <div className="flex flex-wrap items-end gap-3">
              <div className="min-w-[240px] flex-1">
                <Field id="pe-reject-reason" label={t("rejectionReason")}>
                  <Input
                    id="pe-reject-reason"
                    value={rejectReason}
                    onChange={(e) => setRejectReason(e.target.value)}
                  />
                </Field>
              </div>
              <Button
                size="sm"
                variant="danger"
                disabled={!rejectReason.trim() || rejectMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  rejectMutation.mutate(
                    {
                      id: rejectTarget.id,
                      reason: rejectReason.trim(),
                      ifMatch: `"${rejectTarget.rowVersion}"`,
                    },
                    {
                      onSuccess: () => {
                        setRejectTarget(null);
                        setRejectReason("");
                        push(t("rejectedOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("confirmReject")}
              </Button>
              <Button size="sm" variant="ghost" onClick={() => setRejectTarget(null)}>
                {t("cancel")}
              </Button>
            </div>
          </Card>
        ) : null}

        {correctTarget ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("correctEntry", { entryNo: correctTarget.entryNo })}</Overline>
            <div className="grid gap-3 sm:grid-cols-4">
              <Field id="pe-correct-date" label={t("entryDate")}>
                <Input id="pe-correct-date" type="date" value={correctDate} onChange={(e) => setCorrectDate(e.target.value)} />
              </Field>
              <Field id="pe-correct-qty" label={t("quantityDone")}>
                <Input id="pe-correct-qty" type="number" step="any" min="0" value={correctQty} onChange={(e) => setCorrectQty(e.target.value)} />
              </Field>
              <Field id="pe-correct-unit" label={t("unitCode")}>
                <Input id="pe-correct-unit" value={correctUnit} onChange={(e) => setCorrectUnit(e.target.value)} />
              </Field>
              <Field id="pe-correct-reason" label={t("correctionReason")} required>
                <Input id="pe-correct-reason" value={correctReason} onChange={(e) => setCorrectReason(e.target.value)} />
              </Field>
            </div>
            <div className="flex justify-end gap-2">
              <Button size="sm" variant="ghost" onClick={() => setCorrectTarget(null)}>
                {t("cancel")}
              </Button>
              <Button
                size="sm"
                disabled={!correctReason.trim() || correctMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  correctMutation.mutate(
                    {
                      id: correctTarget.id,
                      body: {
                        entryDate: correctDate || null,
                        quantityDone: correctQty ? Number(correctQty) : null,
                        unitCode: correctUnit.trim() || null,
                        reason: correctReason.trim(),
                      },
                      ifMatch: `"${correctTarget.rowVersion}"`,
                    },
                    {
                      onSuccess: () => {
                        setCorrectTarget(null);
                        setCorrectReason("");
                        push(t("correctedOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("confirmCorrect")}
              </Button>
            </div>
          </Card>
        ) : null}

        {canVerify && tab === "queue" && selectedIds.length > 0 ? (
          <div className="flex items-center justify-end">
            <Button
              size="sm"
              disabled={bulkVerifyMutation.isPending}
              onClick={() => {
                setActionError(null);
                bulkVerifyMutation.mutate(selectedIds, {
                  onSuccess: () => {
                    setSelectedIds([]);
                    push(t("bulkVerifiedOk"), "ok");
                  },
                  onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                });
              }}
            >
              <CheckCircle2 className="h-3.5 w-3.5" aria-hidden />
              {t("bulkVerify", { count: selectedIds.length })}
            </Button>
          </div>
        ) : null}

        {activeQuery.isLoading ? (
          <Card className="h-40 animate-pulse" />
        ) : activeQuery.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => activeQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(activeQuery.error))}</InfoBanner>
        ) : rows.length === 0 ? (
          <EmptyState title={t("noEntries")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    {canVerify && tab === "queue" ? <th className="w-10 px-3 py-2 text-start" /> : null}
                    <th className="px-3 py-2 text-start font-medium">{t("entryNo")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("entryDate")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("reportedPct")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("verifiedPct")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((entry) => (
                    <tr key={entry.id} className="border-b border-border last:border-0">
                      {canVerify && tab === "queue" ? (
                        <td className="px-3 py-2">
                          <input
                            type="checkbox"
                            checked={selectedIds.includes(entry.id)}
                            onChange={(e) => {
                              setSelectedIds((prev) =>
                                e.target.checked
                                  ? [...prev, entry.id]
                                  : prev.filter((id) => id !== entry.id),
                              );
                            }}
                          />
                        </td>
                      ) : null}
                      <td className="px-3 py-2 font-medium text-foreground"><span className="num">{entry.entryNo}</span></td>
                      <td className="px-3 py-2 text-muted-foreground"><span className="num">{formatDateValue(entry.entryDate, { locale, numerals })}</span></td>
                      <td className="px-3 py-2"><span className="num">{formatNumber(entry.reportedPct, { locale, numerals })}%
                        {entry.quantityDone != null ? ` (${entry.quantityDone} ${entry.unitCode ?? ""})` : ""}</span></td>
                      <td className="px-3 py-2"><span className="num">{entry.verifiedPct != null
                          ? `${formatNumber(entry.verifiedPct, { locale, numerals })}%`
                          : t("pendingVerification")}</span></td>
                      <td className="px-3 py-2">
                        <StatusChip tone={progressTone(entry.status)}>{entry.status}</StatusChip>
                        {entry.reason ? (
                          <p className="mt-1 text-caption text-danger-900">{entry.reason}</p>
                        ) : null}
                      </td>
                      <td className="px-3 py-2">
                        <div className="flex flex-wrap gap-2">
                          {canVerify && entry.status === "submitted" ? (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => {
                                  setVerifyTarget(entry);
                                  setVerifiedQty(
                                    entry.quantityDone != null ? String(entry.quantityDone) : "",
                                  );
                                  setRejectTarget(null);
                                  setCorrectTarget(null);
                                }}
                              >
                                <CheckCircle2 className="h-3.5 w-3.5" aria-hidden />
                                {t("verify")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                onClick={() => {
                                  setRejectTarget(entry);
                                  setRejectReason("");
                                  setVerifyTarget(null);
                                  setCorrectTarget(null);
                                }}
                              >
                                <XCircle className="h-3.5 w-3.5" aria-hidden />
                                {t("reject")}
                              </Button>
                            </>
                          ) : null}
                          {canCreate && (entry.status === "verified" || entry.status === "rejected" || entry.status === "submitted") ? (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => {
                                setCorrectTarget(entry);
                                setCorrectDate(entry.entryDate?.slice(0, 10) ?? "");
                                setCorrectQty(entry.quantityDone != null ? String(entry.quantityDone) : "");
                                setCorrectUnit(entry.unitCode ?? "");
                                setCorrectReason("");
                                setVerifyTarget(null);
                                setRejectTarget(null);
                              }}
                            >
                              {t("correct")}
                            </Button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
