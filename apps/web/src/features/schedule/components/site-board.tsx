"use client";

import * as React from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Board, type BoardColumnConfig } from "@/components/ui/board";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { ErrorState } from "@/components/ui/error-state";
import { FilterChips } from "@/components/ui/filter-chips";
import { InfoBanner } from "@/components/ui/info-banner";
import { KpiRow } from "@/components/ui/kpi-row";
import { BoardSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { StatusChip } from "@/components/ui/status-chip";
import { ViewSwitch, usePersistedView } from "@/components/ui/view-switch";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { getProjectSchedule, type Activity } from "@/features/schedule/api";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { tenantQueryKey } from "@/features/tenancy";
import { Link } from "@/i18n/navigation";
import type { SemanticState } from "@/lib/status";

const VIEW_OPTIONS = ["board", "list"] as const;

export function SiteBoard() {
  const t = useTranslations("siteBoard");
  const tHome = useTranslations("siteHome");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const { activeProject } = useActiveProject();
  const projectId = activeProject?.id;

  const [view, setView] = usePersistedView("site-board", VIEW_OPTIONS, "board");
  const [filter, setFilter] = React.useState("all");

  const scheduleQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "site-board-schedule", projectId ?? ""),
    queryFn: ({ signal }) => getProjectSchedule(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const today = React.useMemo(() => new Date().toISOString().slice(0, 10), []);

  const allActivities = React.useMemo<Activity[]>(
    () => (scheduleQuery.data?.activities ?? []).filter((a) => a.type !== "summary"),
    [scheduleQuery.data],
  );

  const criticalCount = React.useMemo(
    () => allActivities.filter((a) => a.isCritical).length,
    [allActivities],
  );

  const pinnedCount = React.useMemo(
    () => allActivities.filter((a) => a.isPinned).length,
    [allActivities],
  );

  const activities = React.useMemo(() => {
    if (filter === "critical") return allActivities.filter((a) => a.isCritical);
    if (filter === "pinned") return allActivities.filter((a) => a.isPinned);
    return allActivities;
  }, [allActivities, filter]);

  const columns = React.useMemo<BoardColumnConfig<Activity>[]>(() => {
    const upcoming: Activity[] = [];
    const dueToday: Activity[] = [];
    const inProgress: Activity[] = [];
    const done: Activity[] = [];

    for (const activity of activities) {
      const start = activity.plannedStart ?? activity.earlyStart ?? "";
      const finish = activity.plannedFinish ?? activity.earlyFinish ?? "";

      if (finish && finish < today) {
        done.push(activity);
      } else if (start === today || finish === today) {
        dueToday.push(activity);
      } else if (start && start < today && (!finish || finish >= today)) {
        inProgress.push(activity);
      } else {
        upcoming.push(activity);
      }
    }

    return [
      { id: "upcoming", title: t("colUpcoming"), tone: "neutral", items: upcoming, emptyText: t("emptyColumn") },
      { id: "today", title: t("colToday"), tone: "warn", items: dueToday, emptyText: t("emptyColumn") },
      { id: "inProgress", title: t("colInProgress"), tone: "primary", items: inProgress, emptyText: t("emptyColumn") },
      { id: "done", title: t("colPastDue"), tone: "info", items: done, emptyText: t("emptyColumn") },
    ];
  }, [activities, today, t]);

  const tableColumns = React.useMemo<DataTableColumn<Activity>[]>(
    () => [
      { key: "code", header: t("colCode"), numeric: true, render: (a) => a.activityCode },
      {
        key: "name",
        header: t("colActivity"),
        render: (a) =>
          (locale === "ar" ? a.nameAr ?? a.nameEn : a.nameEn ?? a.nameAr) ?? a.activityCode,
      },
      {
        key: "dates",
        header: t("colDates"),
        numeric: true,
        render: (a) => [a.plannedStart, a.plannedFinish].filter(Boolean).join(" → ") || "—",
      },
      {
        key: "duration",
        header: t("colDuration"),
        numeric: true,
        render: (a) => `${a.durationDays}d`,
      },
      {
        key: "status",
        header: t("colStatus"),
        render: (a) => (
          <StatusChip state={a.isCritical ? "blocked" : "inProgress"}>
            {a.isCritical ? t("critical") : `${a.durationDays}d`}
          </StatusChip>
        ),
      },
    ],
    [locale, t],
  );

  return (
    <>
      <SiteNav />
      <PageHeader
        title={tHome("title")}
        subtitle={tHome("subtitle")}
        actions={
          <ViewSwitch
            ariaLabel={t("viewLabel")}
            value={view}
            onChange={setView}
            options={[
              { value: "board", label: t("viewBoard") },
              { value: "list", label: t("viewList") },
            ]}
          />
        }
      />

      {!projectId ? (
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      ) : scheduleQuery.isLoading ? (
        <BoardSkeleton columns={4} />
      ) : scheduleQuery.isError ? (
        <ErrorState
          title={t("loadErrorTitle")}
          onRetry={() => void scheduleQuery.refetch()}
        />
      ) : (
        <div className="flex flex-col gap-5">
          {criticalCount > 0 ? (
            <InfoBanner tone="warn">
              {t("criticalBanner", { count: criticalCount })}
            </InfoBanner>
          ) : null}

          <KpiRow>
            <StatTile label={t("tileActivities")} value={String(allActivities.length)} />
            <StatTile label={t("colToday")} value={String(columns[1]?.items.length ?? 0)} />
            <StatTile label={t("colInProgress")} value={String(columns[2]?.items.length ?? 0)} />
            <StatTile
              label={t("tileCritical")}
              value={String(criticalCount)}
              tone={criticalCount > 0 ? "danger" : "ok"}
            />
          </KpiRow>

          <FilterChips
            value={filter}
            onChange={setFilter}
            ariaLabel={tHome("title")}
            items={[
              { id: "all", label: t("filterAll"), count: allActivities.length, tone: "neutral" },
              { id: "critical", label: t("critical"), count: criticalCount, tone: "danger" },
              { id: "pinned", label: t("filterPinned"), count: pinnedCount, tone: "warn" },
            ]}
          />

          {view === "list" ? (
            <DataTable
              columns={tableColumns}
              rows={activities}
              getRowKey={(a) => a.id}
              emptyState={<EmptyState title={t("emptyColumn")} />}
            />
          ) : (
            <Board
              ariaLabel={tHome("title")}
              columns={columns}
              getItemKey={(activity) => activity.id}
              renderItem={(activity, colId) => {
                const title =
                  locale === "ar"
                    ? (activity.nameAr ?? activity.nameEn ?? activity.activityCode)
                    : (activity.nameEn ?? activity.nameAr ?? activity.activityCode);
                const columnState: SemanticState =
                  colId === "done"
                    ? "attention"
                    : colId === "today"
                      ? "waiting"
                      : colId === "inProgress"
                        ? "inProgress"
                        : "neutral";
                return (
                  <Link
                    href="/site/schedule"
                    className="flex flex-col gap-2 rounded-md bg-card p-3.5 shadow-hair transition-shadow hover:shadow-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="num text-xs font-semibold text-ink-700">
                        {activity.activityCode}
                      </span>
                      <StatusChip state={activity.isCritical ? "blocked" : columnState}>
                        {activity.isCritical ? t("critical") : `${activity.durationDays}d`}
                      </StatusChip>
                    </div>
                    <p className="truncate text-ui font-semibold text-foreground">{title}</p>
                    <p className="num text-caption text-ink-700">
                      {[activity.plannedStart, activity.plannedFinish].filter(Boolean).join(" → ") || "—"}
                    </p>
                  </Link>
                );
              }}
            />
          )}
        </div>
      )}
    </>
  );
}
