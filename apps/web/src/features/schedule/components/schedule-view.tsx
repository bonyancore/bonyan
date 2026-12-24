"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { CalendarRange, CheckCircle2, Play, Plus, RefreshCw, XCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { useAllProjectWorkPackages } from "@/features/work-packages/queries";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue, formatNumber } from "@/lib/format";
import {
  useApproveBaseline,
  useBaselines,
  useCalculateSchedule,
  useCancelBaseline,
  useCreateActivity,
  useCreateBaseline,
  useCreateProjectSchedule,
  useProjectSchedule,
  useRefreshBaseline,
} from "../queries";

export function ScheduleView() {
  const t = useTranslations("schedule");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.PLANNING_SCHEDULE_VIEW);
  const canManageSchedule = useCan(PERMISSIONS.PLANNING_SCHEDULE_MANAGE);
  const canManageActivity = useCan(PERMISSIONS.PLANNING_ACTIVITY_MANAGE);
  const canViewBaselines = useCan(PERMISSIONS.PLANNING_BASELINE_VIEW);
  const canCreateBaseline = useCan(PERMISSIONS.PLANNING_BASELINE_CREATE);
  const canApproveBaseline = useCan(PERMISSIONS.PLANNING_BASELINE_APPROVE);
  const canViewWps = useCan("core.work_package.view");

  const today = new Date().toISOString().slice(0, 10);
  const [schedName, setSchedName] = useState("Master Schedule");
  const [schedStart, setSchedStart] = useState(today);
  const [wbsCode, setWbsCode] = useState("");
  const [actCode, setActCode] = useState("");
  const [actName, setActName] = useState("");
  const [actType, setActType] = useState("task");
  const [actDuration, setActDuration] = useState("5");
  const [actWp, setActWp] = useState("");
  const [baselineName, setBaselineName] = useState("");
  const [baselineReason, setBaselineReason] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const scheduleQuery = useProjectSchedule(activeProjectId ?? undefined, canView);
  const baselinesQuery = useBaselines(
    activeProjectId ?? undefined,
    Boolean(canViewBaselines && activeProjectId),
  );
  const wpQuery = useAllProjectWorkPackages(activeProjectId ?? undefined, canViewWps);

  const createSchedMutation = useCreateProjectSchedule(activeProjectId ?? undefined);
  const calcMutation = useCalculateSchedule(activeProjectId ?? undefined);
  const createActMutation = useCreateActivity(activeProjectId ?? undefined);
  const createBaseMutation = useCreateBaseline(activeProjectId ?? undefined);
  const refreshBaseMutation = useRefreshBaseline(activeProjectId ?? undefined);
  const approveBaseMutation = useApproveBaseline(activeProjectId ?? undefined);
  const cancelBaseMutation = useCancelBaseline(activeProjectId ?? undefined);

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
          icon={<CalendarRange className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const schedule = scheduleQuery.data;
  const isNotFound =
    scheduleQuery.isError &&
    scheduleQuery.error instanceof ApiError &&
    scheduleQuery.error.status === 404;

  return (
    <>
      <SiteNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          schedule && canManageSchedule ? (
            <Button
              size="sm"
              disabled={calcMutation.isPending}
              onClick={() => {
                setActionError(null);
                calcMutation.mutate(
                  { scheduleId: schedule.id, ifMatch: `"${schedule.rowVersion}"` },
                  {
                    onSuccess: () => push(t("calculatedOk"), "ok"),
                    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                  },
                );
              }}
            >
              <Play className="h-4 w-4" aria-hidden />
              {t("calculateSchedule")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        {scheduleQuery.isLoading ? (
          <Card className="h-40 animate-pulse" />
        ) : isNotFound ? (
          <Card className="space-y-3 p-5">
            <Overline>{t("noScheduleTitle")}</Overline>
            <p className="text-caption text-muted-foreground">{t("noScheduleBody")}</p>
            {canManageSchedule ? (
              <div className="flex flex-wrap items-end gap-3">
                <Field id="sched-name" label={t("scheduleName")}>
                  <Input
                    id="sched-name"
                    value={schedName}
                    onChange={(e) => setSchedName(e.target.value)}
                  />
                </Field>
                <Field id="sched-start" label={t("startDate")}>
                  <Input
                    id="sched-start"
                    type="date"
                    value={schedStart}
                    onChange={(e) => setSchedStart(e.target.value)}
                  />
                </Field>
                <Button
                  size="sm"
                  disabled={!schedName.trim() || createSchedMutation.isPending}
                  onClick={() => {
                    setActionError(null);
                    createSchedMutation.mutate(
                      { name: schedName.trim(), startDate: schedStart, dataDate: schedStart },
                      {
                        onSuccess: () => push(t("scheduleCreatedOk"), "ok"),
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }}
                >
                  <Plus className="h-4 w-4" aria-hidden />
                  {t("createSchedule")}
                </Button>
              </div>
            ) : null}
          </Card>
        ) : scheduleQuery.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => scheduleQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(scheduleQuery.error))}</InfoBanner>
        ) : schedule ? (
          <>
            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Card className="p-4">
                <Overline>{t("scheduleName")}</Overline>
                <p className="text-ui font-medium text-foreground">{schedule.name}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("startDate")}</Overline>
                <p className="num text-ui text-foreground">
                  {formatDateValue(schedule.startDate, { locale, numerals })}
                </p>
              </Card>
              <Card className="p-4">
                <Overline>{t("finishDate")}</Overline>
                <p className="num text-ui text-foreground">
                  {schedule.finishDate
                    ? formatDateValue(schedule.finishDate, { locale, numerals })
                    : "—"}
                </p>
              </Card>
              <Card className="p-4">
                <Overline>{t("activitiesCount")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">
                  {formatNumber(schedule.activities.length, { locale, numerals })}
                </p>
              </Card>
            </div>

            {canManageActivity ? (
              <Card className="space-y-3 p-4">
                <Overline>{t("addActivity")}</Overline>
                <div className="grid gap-2 sm:grid-cols-6">
                  <Input
                    value={wbsCode}
                    onChange={(e) => setWbsCode(e.target.value)}
                    placeholder={t("wbsCode")}
                    aria-label={t("wbsCode")}
                  />
                  <Input
                    value={actCode}
                    onChange={(e) => setActCode(e.target.value)}
                    placeholder={t("activityCode")}
                    aria-label={t("activityCode")}
                  />
                  <Input
                    value={actName}
                    onChange={(e) => setActName(e.target.value)}
                    placeholder={t("activityName")}
                    aria-label={t("activityName")}
                  />
                  <Select
                    value={actType}
                    onChange={(e) => setActType(e.target.value)}
                    aria-label={t("activityType")}
                  >
                    <option value="task">{t("typeTask")}</option>
                    <option value="milestone">{t("typeMilestone")}</option>
                  </Select>
                  <Input
                    type="number"
                    min="0"
                    value={actDuration}
                    onChange={(e) => setActDuration(e.target.value)}
                    placeholder={t("durationDays")}
                    aria-label={t("durationDays")}
                  />
                  <Select
                    value={actWp}
                    onChange={(e) => setActWp(e.target.value)}
                    aria-label={t("workPackage")}
                  >
                    <option value="">{t("noWorkPackage")}</option>
                    {(wpQuery.data ?? []).map((wp) => (
                      <option key={wp.id} value={wp.id}>
                        {wp.code}
                      </option>
                    ))}
                  </Select>
                </div>
                <div className="flex justify-end">
                  <Button
                    size="sm"
                    disabled={!wbsCode.trim() || !actCode.trim() || createActMutation.isPending}
                    onClick={() => {
                      setActionError(null);
                      createActMutation.mutate(
                        {
                          scheduleId: schedule.id,
                          ifMatch: `"${schedule.rowVersion}"`,
                          body: {
                            wbsCode: wbsCode.trim(),
                            activityCode: actCode.trim(),
                            nameEn: actName.trim() || null,
                            nameAr: actName.trim() || null,
                            type: actType,
                            durationDays: Number(actDuration) || 0,
                            workPackageId: actWp || null,
                          },
                        },
                        {
                          onSuccess: () => {
                            setWbsCode("");
                            setActCode("");
                            setActName("");
                            push(t("activityAddedOk"), "ok");
                          },
                          onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                        },
                      );
                    }}
                  >
                    <Plus className="h-4 w-4" aria-hidden />
                    {t("addActivity")}
                  </Button>
                </div>
              </Card>
            ) : null}

            <Card className="overflow-hidden">
              <div className="overflow-x-auto">
                <table className="w-full border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th className="px-3 py-2 text-start font-medium">{t("activityCode")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("activityName")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("durationDays")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("earlyStart")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("earlyFinish")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("totalFloat")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {schedule.activities.map((act) => (
                      <tr key={act.id} className="border-b border-border/60 last:border-0">
                        <td className="num px-3 py-2 font-medium text-foreground">
                          {act.activityCode}
                        </td>
                        <td className="px-3 py-2 text-foreground">
                          {(locale === "ar" ? act.nameAr ?? act.nameEn : act.nameEn ?? act.nameAr) ?? "—"}
                          {act.isCritical ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("critical")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="num px-3 py-2">{act.durationDays}</td>
                        <td className="num px-3 py-2 text-muted-foreground">
                          {act.earlyStart
                            ? formatDateValue(act.earlyStart, { locale, numerals })
                            : "—"}
                        </td>
                        <td className="num px-3 py-2 text-muted-foreground">
                          {act.earlyFinish
                            ? formatDateValue(act.earlyFinish, { locale, numerals })
                            : "—"}
                        </td>
                        <td className="num px-3 py-2">{act.totalFloatDays ?? "—"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          </>
        ) : null}

        {canViewBaselines ? (
          <Card className="space-y-4 p-5">
            <Overline>{t("baselinesTitle")}</Overline>
            {canCreateBaseline ? (
              <div className="flex flex-wrap items-end gap-2">
                <Input
                  className="h-9 w-52"
                  value={baselineName}
                  onChange={(e) => setBaselineName(e.target.value)}
                  placeholder={t("baselineName")}
                  aria-label={t("baselineName")}
                />
                <Input
                  className="h-9 min-w-[200px] flex-1"
                  value={baselineReason}
                  onChange={(e) => setBaselineReason(e.target.value)}
                  placeholder={t("baselineReason")}
                  aria-label={t("baselineReason")}
                />
                <Button
                  size="sm"
                  disabled={!baselineName.trim() || createBaseMutation.isPending}
                  onClick={() => {
                    setActionError(null);
                    createBaseMutation.mutate(
                      {
                        name: baselineName.trim(),
                        changeReason: baselineReason.trim() || null,
                      },
                      {
                        onSuccess: () => {
                          setBaselineName("");
                          setBaselineReason("");
                          push(t("baselineCreatedOk"), "ok");
                        },
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }}
                >
                  <Plus className="h-4 w-4" aria-hidden />
                  {t("createBaseline")}
                </Button>
              </div>
            ) : null}

            {(baselinesQuery.data ?? []).length === 0 ? (
              <p className="text-caption text-muted-foreground">{t("noBaselines")}</p>
            ) : (
              <div className="space-y-2">
                {(baselinesQuery.data ?? []).map((b) => (
                  <div
                    key={b.id}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border p-3"
                  >
                    <div className="space-y-0.5">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="num font-medium text-foreground">
                          {b.baselineNo} · v{b.version}
                        </span>
                        <span className="text-ui text-foreground">{b.name}</span>
                        <StatusChip
                          tone={
                            b.status === "approved"
                              ? "ok"
                              : b.status === "cancelled"
                                ? "neutral"
                                : "info"
                          }
                        >
                          {b.status}
                        </StatusChip>
                        {b.isCurrent ? (
                          <Chip tone="ok" marker={false}>
                            {t("currentBaseline")}
                          </Chip>
                        ) : null}
                      </div>
                      {b.changeReason ? (
                        <p className="text-caption text-muted-foreground">{b.changeReason}</p>
                      ) : null}
                    </div>
                    <div className="flex flex-wrap gap-2">
                      {b.status === "draft" && canCreateBaseline ? (
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={refreshBaseMutation.isPending}
                          onClick={() =>
                            refreshBaseMutation.mutate(
                              { baselineId: b.id, ifMatch: `"${b.rowVersion}"` },
                              {
                                onSuccess: () => push(t("baselineRefreshedOk"), "ok"),
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            )
                          }
                        >
                          <RefreshCw className="h-3.5 w-3.5" aria-hidden />
                          {t("refreshBaseline")}
                        </Button>
                      ) : null}
                      {b.status === "draft" && canApproveBaseline ? (
                        <Button
                          size="sm"
                          disabled={approveBaseMutation.isPending}
                          onClick={() =>
                            approveBaseMutation.mutate(
                              {
                                baselineId: b.id,
                                changeReason: b.changeReason,
                                ifMatch: `"${b.rowVersion}"`,
                              },
                              {
                                onSuccess: () => push(t("baselineApprovedOk"), "ok"),
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            )
                          }
                        >
                          <CheckCircle2 className="h-3.5 w-3.5" aria-hidden />
                          {t("approveBaseline")}
                        </Button>
                      ) : null}
                      {b.status === "draft" && canCreateBaseline ? (
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={cancelBaseMutation.isPending}
                          onClick={() =>
                            cancelBaseMutation.mutate(
                              { baselineId: b.id, ifMatch: `"${b.rowVersion}"` },
                              {
                                onSuccess: () => push(t("baselineCancelledOk"), "ok"),
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            )
                          }
                        >
                          <XCircle className="h-3.5 w-3.5" aria-hidden />
                          {t("cancelBaseline")}
                        </Button>
                      ) : null}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </Card>
        ) : null}
      </div>
    </>
  );
}
