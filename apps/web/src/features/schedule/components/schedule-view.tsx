"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import * as Dialog from "@radix-ui/react-dialog";
import {
  CalendarRange,
  CheckCircle2,
  Lock,
  LockOpen,
  Pencil,
  Play,
  Plus,
  RefreshCw,
  Upload,
  X,
  XCircle,
} from "lucide-react";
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
import type { Activity } from "../api";
import {
  useApproveBaseline,
  useBaselines,
  useCalculateSchedule,
  useCancelBaseline,
  useCreateActivity,
  useCreateActivityDependency,
  useCreateBaseline,
  useCreateProjectSchedule,
  useDeleteActivity,
  useDeleteActivityDependency,
  useFreezeSchedule,
  useImportSchedule,
  useProjectSchedule,
  useRefreshBaseline,
  useUnfreezeSchedule,
  useUpdateActivity,
  useUpdateSchedule,
} from "../queries";
import { EditActivityDrawer } from "./edit-activity-drawer";
import { GanttChart } from "./gantt-chart";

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
  const [editingActivity, setEditingActivity] = useState<Activity | null>(null);
  const [importOpen, setImportOpen] = useState(false);
  const [csvText, setCsvText] = useState("");
  const [importError, setImportError] = useState<string | null>(null);
  const [editSchedOpen, setEditSchedOpen] = useState(false);
  const [editSchedName, setEditSchedName] = useState("");
  const [editSchedStart, setEditSchedStart] = useState("");
  const [editSchedDataDate, setEditSchedDataDate] = useState("");
  const [depPredId, setDepPredId] = useState("");
  const [depSuccId, setDepSuccId] = useState("");
  const [depType, setDepType] = useState("FS");
  const [depLag, setDepLag] = useState("0");

  const scheduleQuery = useProjectSchedule(activeProjectId ?? undefined, canView);
  const baselinesQuery = useBaselines(
    activeProjectId ?? undefined,
    Boolean(canViewBaselines && activeProjectId),
  );
  const wpQuery = useAllProjectWorkPackages(activeProjectId ?? undefined, canViewWps);

  const createSchedMutation = useCreateProjectSchedule(activeProjectId ?? undefined);
  const calcMutation = useCalculateSchedule(activeProjectId ?? undefined);
  const freezeMutation = useFreezeSchedule(activeProjectId ?? undefined);
  const unfreezeMutation = useUnfreezeSchedule(activeProjectId ?? undefined);
  const importMutation = useImportSchedule(activeProjectId ?? undefined);
  const createActMutation = useCreateActivity(activeProjectId ?? undefined);
  const updateActMutation = useUpdateActivity(activeProjectId ?? undefined);
  const deleteActMutation = useDeleteActivity(activeProjectId ?? undefined);
  const updateSchedMutation = useUpdateSchedule(activeProjectId ?? undefined);
  const createDepMutation = useCreateActivityDependency(activeProjectId ?? undefined);
  const deleteDepMutation = useDeleteActivityDependency(activeProjectId ?? undefined);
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
  const isFrozen = schedule?.status === "frozen";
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
            <div className="flex flex-wrap items-center gap-2">
              {!isFrozen ? (
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setImportError(null);
                    setImportOpen(true);
                  }}
                >
                  <Upload className="h-4 w-4" aria-hidden />
                  {t("importCsv")}
                </Button>
              ) : null}
              <Button
                size="sm"
                variant="outline"
                disabled={freezeMutation.isPending || unfreezeMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  const ifMatch = `"${schedule.rowVersion}"`;
                  if (isFrozen) {
                    unfreezeMutation.mutate(
                      { scheduleId: schedule.id, ifMatch },
                      {
                        onSuccess: () => push(t("scheduleUnfrozenOk"), "ok"),
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  } else {
                    freezeMutation.mutate(
                      { scheduleId: schedule.id, ifMatch },
                      {
                        onSuccess: () => push(t("scheduleFrozenOk"), "ok"),
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }
                }}
              >
                {isFrozen ? (
                  <LockOpen className="h-4 w-4" aria-hidden />
                ) : (
                  <Lock className="h-4 w-4" aria-hidden />
                )}
                {isFrozen ? t("unfreezeSchedule") : t("freezeSchedule")}
              </Button>
              <Button
                size="sm"
                variant="outline"
                disabled={isFrozen}
                onClick={() => {
                  setEditSchedName(schedule.name);
                  setEditSchedStart(schedule.startDate?.slice(0, 10) ?? "");
                  setEditSchedDataDate(schedule.dataDate?.slice(0, 10) ?? "");
                  setEditSchedOpen(true);
                }}
              >
                <Pencil className="h-4 w-4" aria-hidden />
                {t("editSchedule")}
              </Button>
              <Button
                size="sm"
                disabled={isFrozen || calcMutation.isPending}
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
            </div>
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
          <InfoBanner
            tone="danger"
            action={
              <Button size="sm" variant="outline" onClick={() => scheduleQuery.refetch()}>
                {tCommon("retry")}
              </Button>
            }
          >
            {tErrors(resolveErrorKey(scheduleQuery.error))}
          </InfoBanner>
        ) : schedule ? (
          <>
            {isFrozen ? <InfoBanner tone="warn">{t("frozenNotice")}</InfoBanner> : null}

            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Card className="p-4">
                <Overline>{t("scheduleName")}</Overline>
                <div className="flex flex-wrap items-center gap-2">
                  <p className="text-ui font-medium text-foreground">{schedule.name}</p>
                  <StatusChip tone={isFrozen ? "warn" : "ok"}>
                    {isFrozen ? t("statusFrozen") : t("statusActive")}
                  </StatusChip>
                </div>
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

            {schedule.activities.length > 0 ? (
              <GanttChart
                schedule={schedule}
                numerals={numerals}
                onSelectActivity={canManageActivity ? (act) => setEditingActivity(act) : undefined}
              />
            ) : null}

            {canManageActivity && !isFrozen ? (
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
                      {canManageActivity ? (
                        <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
                      ) : null}
                    </tr>
                  </thead>
                  <tbody>
                    {schedule.activities.map((act) => (
                      <tr key={act.id} className="border-b border-border/60 last:border-0">
                        <td className="px-3 py-2 font-medium text-foreground"><span className="num">{act.activityCode}</span></td>
                        <td className="px-3 py-2 text-foreground">
                          {(locale === "ar" ? act.nameAr ?? act.nameEn : act.nameEn ?? act.nameAr) ??
                            "—"}
                          {act.isCritical ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("critical")}
                            </Chip>
                          ) : null}
                          {act.isPinned ? (
                            <Chip tone="warn" marker={false} className="ms-2">
                              {t("pinned")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="px-3 py-2"><span className="num">{act.durationDays}</span></td>
                        <td className="px-3 py-2 text-muted-foreground"><span className="num">{act.earlyStart
                            ? formatDateValue(act.earlyStart, { locale, numerals })
                            : "—"}</span></td>
                        <td className="px-3 py-2 text-muted-foreground"><span className="num">{act.earlyFinish
                            ? formatDateValue(act.earlyFinish, { locale, numerals })
                            : "—"}</span></td>
                        <td className="px-3 py-2"><span className="num">{act.totalFloatDays ?? "—"}</span></td>
                        {canManageActivity ? (
                          <td className="px-3 py-2 text-end">
                            <Button
                              size="sm"
                              variant="ghost"
                              aria-label={t("editActivity")}
                              onClick={() => setEditingActivity(act)}
                            >
                              <Pencil className="h-3.5 w-3.5" aria-hidden />
                              {t("editActivity")}
                            </Button>
                          </td>
                        ) : null}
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

      <EditActivityDrawer
        activity={editingActivity}
        open={Boolean(editingActivity)}
        frozen={Boolean(isFrozen)}
        saving={updateActMutation.isPending}
        deleting={deleteActMutation.isPending}
        onOpenChange={(next) => {
          if (!next) {
            setEditingActivity(null);
          }
        }}
        onSave={async (activity, body) => {
          await updateActMutation.mutateAsync({
            activityId: activity.id,
            body,
            ifMatch: `"${activity.rowVersion}"`,
          });
          setEditingActivity(null);
          push(t("activityUpdatedOk"), "ok");
        }}
        onDelete={async (activity) => {
          await deleteActMutation.mutateAsync({
            activityId: activity.id,
            ifMatch: `"${activity.rowVersion}"`,
          });
          setEditingActivity(null);
          push(t("activityDeletedOk"), "ok");
        }}
      />

      {schedule ? (
        <Card className="mt-4 space-y-3 p-5">
          <Overline>{t("dependencies")}</Overline>
          {canManageActivity && !isFrozen && schedule.activities.length >= 2 ? (
            <div className="flex flex-wrap items-end gap-3">
              <Field id="dep-pred" label={t("predecessor")}>
                <Select id="dep-pred" value={depPredId} onChange={(e) => setDepPredId(e.target.value)}>
                  <option value="">—</option>
                  {schedule.activities.map((a) => (
                    <option key={a.id} value={a.id}>{a.activityCode} {locale === "ar" ? a.nameAr ?? a.nameEn ?? "" : a.nameEn ?? a.nameAr ?? ""}</option>
                  ))}
                </Select>
              </Field>
              <Field id="dep-succ" label={t("successor")}>
                <Select id="dep-succ" value={depSuccId} onChange={(e) => setDepSuccId(e.target.value)}>
                  <option value="">—</option>
                  {schedule.activities.map((a) => (
                    <option key={a.id} value={a.id}>{a.activityCode} {locale === "ar" ? a.nameAr ?? a.nameEn ?? "" : a.nameEn ?? a.nameAr ?? ""}</option>
                  ))}
                </Select>
              </Field>
              <Field id="dep-type" label={t("dependencyType")}>
                <Select id="dep-type" value={depType} onChange={(e) => setDepType(e.target.value)}>
                  <option value="FS">FS</option>
                  <option value="SS">SS</option>
                  <option value="FF">FF</option>
                  <option value="SF">SF</option>
                </Select>
              </Field>
              <Field id="dep-lag" label={t("lagDays")}>
                <Input id="dep-lag" type="number" className="num w-24" value={depLag} onChange={(e) => setDepLag(e.target.value)} />
              </Field>
              <Button
                size="sm"
                disabled={!depPredId || !depSuccId || depPredId === depSuccId || createDepMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  createDepMutation.mutate(
                    {
                      successorActivityId: depSuccId,
                      body: {
                        predecessorActivityId: depPredId,
                        type: depType,
                        lagDays: Number(depLag) || 0,
                      },
                    },
                    {
                      onSuccess: () => {
                        setDepPredId("");
                        setDepSuccId("");
                        setDepLag("0");
                        push(t("dependencyAddedOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                <Plus className="h-4 w-4" aria-hidden />
                {t("addDependency")}
              </Button>
            </div>
          ) : null}

          {schedule.dependencies.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noDependencies")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {schedule.dependencies.map((dep) => {
                const pred = schedule.activities.find((a) => a.id === dep.predecessorActivityId);
                const succ = schedule.activities.find((a) => a.id === dep.successorActivityId);
                return (
                  <li key={dep.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                    <span>
                      <span className="num font-medium">{pred?.activityCode ?? dep.predecessorActivityId.slice(0, 8)}</span>
                      {" → "}
                      <span className="num font-medium">{succ?.activityCode ?? dep.successorActivityId.slice(0, 8)}</span>
                      <span className="ms-2 text-caption text-muted-foreground">
                        {dep.type}{dep.lagDays ? ` +${dep.lagDays}d` : ""}
                      </span>
                    </span>
                    {canManageActivity && !isFrozen ? (
                      <Button
                        size="sm"
                        variant="ghost"
                        disabled={deleteDepMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          deleteDepMutation.mutate(
                            {
                              scheduleId: schedule.id,
                              dependencyId: dep.id,
                              ifMatch: `"${schedule.rowVersion}"`,
                            },
                            {
                              onSuccess: () => push(t("dependencyDeletedOk"), "ok"),
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        {t("remove")}
                      </Button>
                    ) : null}
                  </li>
                );
              })}
            </ul>
          )}
        </Card>
      ) : null}

      {schedule ? (
        <Dialog.Root open={editSchedOpen} onOpenChange={setEditSchedOpen}>
          <Dialog.Portal>
            <Dialog.Overlay className="fixed inset-0 z-40 bg-ink-950/40" />
            <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[min(92vw,480px)] -translate-x-1/2 -translate-y-1/2 rtl:translate-x-1/2 rounded-lg border border-border bg-card p-6 text-card-foreground shadow-lg outline-none">
              <div className="flex items-start justify-between gap-4">
                <Dialog.Title className="text-h2 text-foreground">{t("editScheduleTitle")}</Dialog.Title>
                <Dialog.Close
                  aria-label={tCommon("cancel")}
                  className="rounded-md p-1.5 text-muted-foreground transition-colors hover:bg-hover hover:text-foreground"
                >
                  <X className="size-4" aria-hidden />
                </Dialog.Close>
              </div>
              <div className="mt-4 space-y-3">
                <Field id="edit-sched-name" label={t("scheduleName")} required>
                  <Input id="edit-sched-name" value={editSchedName} onChange={(e) => setEditSchedName(e.target.value)} />
                </Field>
                <div className="grid gap-3 sm:grid-cols-2">
                  <Field id="edit-sched-start" label={t("startDate")}>
                    <Input id="edit-sched-start" type="date" value={editSchedStart} onChange={(e) => setEditSchedStart(e.target.value)} />
                  </Field>
                  <Field id="edit-sched-data" label={t("dataDate")}>
                    <Input id="edit-sched-data" type="date" value={editSchedDataDate} onChange={(e) => setEditSchedDataDate(e.target.value)} />
                  </Field>
                </div>
              </div>
              <div className="mt-5 flex items-center justify-end gap-2">
                <Button size="sm" variant="outline" onClick={() => setEditSchedOpen(false)}>
                  {tCommon("cancel")}
                </Button>
                <Button
                  size="sm"
                  disabled={!editSchedName.trim() || updateSchedMutation.isPending}
                  onClick={() => {
                    setActionError(null);
                    updateSchedMutation.mutate(
                      {
                        scheduleId: schedule.id,
                        body: {
                          name: editSchedName.trim(),
                          startDate: editSchedStart || null,
                          dataDate: editSchedDataDate || null,
                        },
                        ifMatch: `"${schedule.rowVersion}"`,
                      },
                      {
                        onSuccess: () => {
                          setEditSchedOpen(false);
                          push(t("scheduleUpdatedOk"), "ok");
                        },
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }}
                >
                  {t("editSchedule")}
                </Button>
              </div>
            </Dialog.Content>
          </Dialog.Portal>
        </Dialog.Root>
      ) : null}

      {schedule ? (
        <Dialog.Root open={importOpen} onOpenChange={setImportOpen}>
          <Dialog.Portal>
            <Dialog.Overlay className="fixed inset-0 z-40 bg-ink-950/40" />
            <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[min(92vw,560px)] -translate-x-1/2 -translate-y-1/2 rtl:translate-x-1/2 rounded-lg border border-border bg-card p-6 text-card-foreground shadow-lg outline-none">
              <div className="flex items-start justify-between gap-4">
                <div>
                  <Dialog.Title className="text-h2 text-foreground">
                    {t("importCsvTitle")}
                  </Dialog.Title>
                  <Dialog.Description className="mt-1 text-caption text-muted-foreground">
                    {t("importCsvBody")}
                  </Dialog.Description>
                </div>
                <Dialog.Close
                  aria-label={tCommon("cancel")}
                  className="rounded-md p-1.5 text-muted-foreground transition-colors hover:bg-hover hover:text-foreground"
                >
                  <X className="size-4" aria-hidden />
                </Dialog.Close>
              </div>

              <div className="mt-4 space-y-3">
                {importError ? <InfoBanner tone="danger">{importError}</InfoBanner> : null}
                <Field id="schedule-import-csv" label={t("importCsvLabel")}>
                  <textarea
                    id="schedule-import-csv"
                    rows={8}
                    value={csvText}
                    onChange={(e) => setCsvText(e.target.value)}
                    placeholder={t("importCsvPlaceholder")}
                    className="w-full rounded-md border border-border bg-background p-3 font-mono text-caption text-foreground outline-none focus-visible:ring-2 focus-visible:ring-primary"
                  />
                </Field>
              </div>

              <div className="mt-5 flex items-center justify-end gap-2">
                <Button size="sm" variant="outline" onClick={() => setImportOpen(false)}>
                  {tCommon("cancel")}
                </Button>
                <Button
                  size="sm"
                  disabled={!csvText.trim() || importMutation.isPending}
                  onClick={() => {
                    setImportError(null);
                    importMutation.mutate(
                      {
                        scheduleId: schedule.id,
                        csv: csvText,
                        ifMatch: `"${schedule.rowVersion}"`,
                      },
                      {
                        onSuccess: () => {
                          setCsvText("");
                          setImportOpen(false);
                          push(t("importCsvOk"), "ok");
                        },
                        onError: (err) => setImportError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }}
                >
                  <Upload className="h-4 w-4" aria-hidden />
                  {t("importCsv")}
                </Button>
              </div>
            </Dialog.Content>
          </Dialog.Portal>
        </Dialog.Root>
      ) : null}
    </>
  );
}
