"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { ClipboardCheck, Plus, RotateCcw, Send } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue, formatNumber } from "@/lib/format";
import type { DailyReport } from "../api";
import {
  useCreateDailyReport,
  useDailyReports,
  useEditDailyReport,
  useReopenDailyReport,
  useReturnDailyReport,
  useReviewDailyReport,
  useSubmitDailyReport,
} from "../queries";

function statusTone(status: string): "neutral" | "info" | "ok" | "warn" {
  switch (status) {
    case "reviewed":
      return "ok";
    case "submitted":
      return "info";
    case "returned":
      return "warn";
    case "locked":
      return "neutral";
    default:
      return "neutral";
  }
}

export function DailyReportsView() {
  const t = useTranslations("dailyReports");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.PLANNING_DAILY_REPORT_VIEW);
  const canCreate = useCan(PERMISSIONS.PLANNING_DAILY_REPORT_CREATE);
  const canReview = useCan(PERMISSIONS.PLANNING_DAILY_REPORT_REVIEW);

  const [reportDate, setReportDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [selected, setSelected] = useState<DailyReport | null>(null);
  const [weather, setWeather] = useState("");
  const [manpowerTotal, setManpowerTotal] = useState("0");
  const [workStopped, setWorkStopped] = useState(false);
  const [summaryNote, setSummaryNote] = useState("");
  const [reviewNote, setReviewNote] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const query = useDailyReports(activeProjectId ?? undefined);
  const createMutation = useCreateDailyReport(activeProjectId ?? undefined);
  const editMutation = useEditDailyReport(activeProjectId ?? undefined);
  const submitMutation = useSubmitDailyReport(activeProjectId ?? undefined);
  const reviewMutation = useReviewDailyReport(activeProjectId ?? undefined);
  const returnMutation = useReturnDailyReport(activeProjectId ?? undefined);
  const reopenMutation = useReopenDailyReport(activeProjectId ?? undefined);

  const selectReport = (r: DailyReport) => {
    setSelected(r);
    setWeather(r.weather ?? "");
    setManpowerTotal(String(r.manpowerTotal));
    setWorkStopped(r.workStopped);
    setSummaryNote(r.summaryNote ?? "");
    setReviewNote("");
    setActionError(null);
  };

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
          icon={<ClipboardCheck className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const reports = query.data ?? [];
  const activeReport = selected
    ? reports.find((r) => r.id === selected.id) ?? selected
    : null;

  return (
    <>
      <SiteNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        {canCreate ? (
          <Card className="flex flex-wrap items-end gap-3 p-4">
            <Field id="dr-date" label={t("reportDate")}>
              <Input
                id="dr-date"
                type="date"
                className="h-9 w-44"
                value={reportDate}
                onChange={(e) => setReportDate(e.target.value)}
              />
            </Field>
            <Button
              size="sm"
              disabled={!reportDate || createMutation.isPending}
              onClick={() => {
                setActionError(null);
                createMutation.mutate(reportDate, {
                  onSuccess: (created) => {
                    selectReport(created);
                    push(t("createdOk"), "ok");
                  },
                  onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                });
              }}
            >
              <Plus className="h-4 w-4" aria-hidden />
              {t("createReport")}
            </Button>
          </Card>
        ) : null}

        {query.isLoading ? (
          <Card className="h-40 animate-pulse" />
        ) : query.isError ? (
          <InfoBanner tone="danger">{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : reports.length === 0 ? (
          <EmptyState title={t("noReports")} />
        ) : (
          <div className="grid gap-4 lg:grid-cols-2">
            <Card className="overflow-hidden">
              <div className="overflow-x-auto">
                <table className="w-full border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th className="px-3 py-2 text-start font-medium">{t("reportNo")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("reportDate")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("manpower")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {reports.map((r) => (
                      <tr
                        key={r.id}
                        onClick={() => selectReport(r)}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${activeReport?.id === r.id ? "bg-hover" : ""}`}
                      >
                        <td className="num px-3 py-2 font-medium text-foreground">
                          {r.reportNo}
                        </td>
                        <td className="num px-3 py-2 text-muted-foreground">
                          {formatDateValue(r.reportDate, { locale, numerals })}
                        </td>
                        <td className="num px-3 py-2">
                          {formatNumber(r.manpowerTotal, { locale, numerals })}
                        </td>
                        <td className="px-3 py-2">
                          <div className="flex flex-wrap items-center gap-1">
                            <StatusChip tone={statusTone(r.status)}>{r.status}</StatusChip>
                            {r.isLate ? (
                              <Chip tone="warn" marker={false}>
                                {t("late")}
                              </Chip>
                            ) : null}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>

            <Card className="space-y-4 p-5">
              {!activeReport ? (
                <EmptyState
                  icon={<ClipboardCheck className="h-6 w-6" />}
                  title={t("selectReport")}
                />
              ) : (
                <>
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <Overline>
                      {activeReport.reportNo} ·{" "}
                      {formatDateValue(activeReport.reportDate, { locale, numerals })}
                    </Overline>
                    <StatusChip tone={statusTone(activeReport.status)}>
                      {activeReport.status}
                    </StatusChip>
                  </div>

                  {activeReport.status === "locked" ? (
                    <InfoBanner tone="info">
                      {t("lockedNote")}
                      {activeReport.lockedAt
                        ? ` · ${t("lockedAt")}: ${formatDateValue(activeReport.lockedAt, { locale, numerals })}`
                        : ""}
                    </InfoBanner>
                  ) : null}

                  {activeReport.reviewNote ? (
                    <InfoBanner tone="info">
                      {t("reviewNote")}: {activeReport.reviewNote}
                    </InfoBanner>
                  ) : null}

                  {canCreate &&
                  (activeReport.status === "draft" || activeReport.status === "returned") ? (
                    <div className="space-y-3">
                      <div className="grid gap-3 sm:grid-cols-2">
                        <Field id="dr-weather" label={t("weather")}>
                          <Input
                            id="dr-weather"
                            value={weather}
                            onChange={(e) => setWeather(e.target.value)}
                          />
                        </Field>
                        <Field id="dr-manpower" label={t("manpower")}>
                          <Input
                            id="dr-manpower"
                            type="number"
                            min="0"
                            value={manpowerTotal}
                            onChange={(e) => setManpowerTotal(e.target.value)}
                          />
                        </Field>
                      </div>
                      <label className="flex items-center gap-2 text-ui">
                        <input
                          type="checkbox"
                          checked={workStopped}
                          onChange={(e) => setWorkStopped(e.target.checked)}
                        />
                        {t("workStopped")}
                      </label>
                      <Field id="dr-summary" label={t("summaryNote")}>
                        <Textarea
                          id="dr-summary"
                          rows={3}
                          value={summaryNote}
                          onChange={(e) => setSummaryNote(e.target.value)}
                        />
                      </Field>
                      <div className="flex flex-wrap justify-end gap-2">
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={editMutation.isPending}
                          onClick={() => {
                            setActionError(null);
                            editMutation.mutate(
                              {
                                id: activeReport.id,
                                ifMatch: `"${activeReport.rowVersion}"`,
                                body: {
                                  weather: weather.trim() || null,
                                  manpowerTotal: Number(manpowerTotal) || 0,
                                  workStopped,
                                  summaryNote: summaryNote.trim() || null,
                                },
                              },
                              {
                                onSuccess: (updated) => {
                                  selectReport(updated);
                                  push(t("savedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          {t("saveDraft")}
                        </Button>
                        <Button
                          size="sm"
                          disabled={submitMutation.isPending}
                          onClick={() => {
                            setActionError(null);
                            submitMutation.mutate(
                              {
                                id: activeReport.id,
                                ifMatch: `"${activeReport.rowVersion}"`,
                              },
                              {
                                onSuccess: (updated) => {
                                  selectReport(updated);
                                  push(t("submittedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          <Send className="h-3.5 w-3.5" aria-hidden />
                          {t("submit")}
                        </Button>
                      </div>
                    </div>
                  ) : (
                    <div className="grid grid-cols-2 gap-2 text-ui">
                      <span className="text-muted-foreground">{t("weather")}</span>
                      <span>{activeReport.weather ?? "—"}</span>
                      <span className="text-muted-foreground">{t("manpower")}</span>
                      <span className="num">{activeReport.manpowerTotal}</span>
                      <span className="text-muted-foreground">{t("workStopped")}</span>
                      <span>{activeReport.workStopped ? t("yes") : t("no")}</span>
                      <span className="text-muted-foreground">{t("summaryNote")}</span>
                      <span>{activeReport.summaryNote ?? "—"}</span>
                    </div>
                  )}

                  {canReview && activeReport.status === "submitted" ? (
                    <div className="space-y-3 border-t border-border pt-3">
                      <Field id="dr-review-note" label={t("reviewNote")}>
                        <Input
                          id="dr-review-note"
                          value={reviewNote}
                          onChange={(e) => setReviewNote(e.target.value)}
                        />
                      </Field>
                      <div className="flex justify-end gap-2">
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={returnMutation.isPending}
                          onClick={() => {
                            setActionError(null);
                            returnMutation.mutate(
                              {
                                id: activeReport.id,
                                note: reviewNote.trim() || null,
                                ifMatch: `"${activeReport.rowVersion}"`,
                              },
                              {
                                onSuccess: (updated) => {
                                  selectReport(updated);
                                  push(t("returnedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          <RotateCcw className="h-3.5 w-3.5" aria-hidden />
                          {t("returnReport")}
                        </Button>
                        <Button
                          size="sm"
                          disabled={reviewMutation.isPending}
                          onClick={() => {
                            setActionError(null);
                            reviewMutation.mutate(
                              {
                                id: activeReport.id,
                                note: reviewNote.trim() || null,
                                ifMatch: `"${activeReport.rowVersion}"`,
                              },
                              {
                                onSuccess: (updated) => {
                                  selectReport(updated);
                                  push(t("reviewedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          {t("approveReview")}
                        </Button>
                      </div>
                    </div>
                  ) : null}

                  {canReview &&
                  (activeReport.status === "locked" || activeReport.status === "reviewed") ? (
                    <div className="space-y-3 border-t border-border pt-3">
                      <Field id="dr-reopen-note" label={t("reopenNote")}>
                        <Input
                          id="dr-reopen-note"
                          value={reviewNote}
                          onChange={(e) => setReviewNote(e.target.value)}
                        />
                      </Field>
                      <div className="flex justify-end">
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={reopenMutation.isPending}
                          onClick={() => {
                            setActionError(null);
                            reopenMutation.mutate(
                              {
                                id: activeReport.id,
                                note: reviewNote.trim() || null,
                                ifMatch: `"${activeReport.rowVersion}"`,
                              },
                              {
                                onSuccess: (updated) => {
                                  selectReport(updated);
                                  push(t("reopenedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          <RotateCcw className="h-3.5 w-3.5" aria-hidden />
                          {t("reopen")}
                        </Button>
                      </div>
                    </div>
                  ) : null}
                </>
              )}
            </Card>
          </div>
        )}
      </div>
    </>
  );
}
