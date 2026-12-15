"use client";

import { useFormatter, useTranslations } from "next-intl";
import { Money } from "@/components/i18n/money";
import type { Currency } from "@/i18n/formats";
import { Reveal } from "@/components/motion/reveal";
import { PageHeader } from "@/components/shell/page-header";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { KpiTile } from "@/features/dashboard/kpi-tile";
import { PackageProgress } from "@/features/dashboard/package-progress";
import { useActiveProject } from "@/features/projects/active-project";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { listApprovalBacklog } from "@/features/approvals/api";
import { useQuery } from "@tanstack/react-query";
import { useProjectDashboard, useTradeScorecard, useReportingExceptionSummary } from "@/features/reporting/queries";
import { resolveErrorKey } from "@/lib/api/errors";

export default function HomePage() {
  const nav = useTranslations("nav");
  const t = useTranslations("dashboard");
  const tErrors = useTranslations("errors");
  const format = useFormatter();
  const { activeProject, activeProjectId } = useActiveProject();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  const dashboardQuery = useProjectDashboard(activeProjectId ?? undefined);
  const scorecardQuery = useTradeScorecard(activeProjectId ?? undefined);
  const exceptionSummaryQuery = useReportingExceptionSummary(activeProjectId ?? undefined);
  const backlogQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-backlog", activeProjectId ?? ""),
    queryFn: ({ signal }) => listApprovalBacklog(activeProjectId ? { projectId: activeProjectId } : undefined, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 30 * 1000,
  });


  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  if (dashboardQuery.isLoading) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
          {[0, 1, 2, 3].map((i) => (
            <Card key={i} className="h-32 animate-pulse" />
          ))}
        </div>
      </>
    );
  }

  if (dashboardQuery.isError) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <InfoBanner tone="danger">
          {tErrors(resolveErrorKey(dashboardQuery.error))}
        </InfoBanner>
      </>
    );
  }

  const data = dashboardQuery.data!;
  const currency = (data.cost?.currency ?? activeProject?.contractCurrency ?? "EGP") as Currency;
  const contractValue = data.cost?.committed ?? 0;
  const progressActual = data.actualPct ?? 0;
  const progressPlanned = data.plannedPct ?? 0;
  const cashValue = data.cost?.paid ?? 0;
  const backlogRows = backlogQuery.data ?? [];
  const approvalsOpen = backlogQuery.isSuccess ? backlogRows.length : data.tradesAtRisk;
  const approvalsOverdue = backlogQuery.isSuccess ? backlogRows.filter((r) => r.isOverdue).length : data.tradesLate;

  const packages = (scorecardQuery.data ?? []).map((row) => ({
    name: row.nameAr ?? row.code ?? row.workPackageId,
    actual: (row.actualPct ?? 0) * 100,
    planned: (row.plannedPct ?? 0) * 100,
  }));
  const progressTrend = packages.map((p) => p.actual);

  const points = Math.round((progressActual - progressPlanned) * 100);

  return (
    <>
      <PageHeader title={nav("home")} />

      <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
        <KpiTile
          order={0}
          label={t("kpi.contract")}
          value={<Money value={contractValue} currency={currency} compact />}
          note={
            <Chip tone="neutral" marker={false}>
              {t("note.variations", {
                percent: format.number(data.cost?.overrun ?? 0, "percent"),
              })}
            </Chip>
          }
          trend={[]}
        />
        <KpiTile
          order={1}
          label={t("kpi.progress")}
          value={
            <span className="num">{format.number(progressActual, "percent")}</span>
          }
          note={<Chip tone="ok">{t("note.ahead", { points })}</Chip>}
          trend={progressTrend}
        />
        <KpiTile
          order={2}
          label={t("kpi.cash")}
          value={<Money value={cashValue} currency={currency} compact />}
          note={
            <Chip tone="neutral" marker={false}>
              {t("note.runway", { weeks: 0 })}
            </Chip>
          }
          trend={[]}
        />
        <KpiTile
          order={3}
          label={t("kpi.approvals")}
          value={<span className="num">{approvalsOpen}</span>}
          note={
            <Chip tone="danger">
              {t("note.overdue", { count: approvalsOverdue })}
            </Chip>
          }
          trend={[]}
        />
      </div>

      <div className="grid gap-4 xl:grid-cols-3">
        <Reveal delay={0.2} className="xl:col-span-2">
          <Card className="flex h-full flex-col gap-5 p-5">
            <div className="flex items-center gap-4">
              <div>
                <Overline className="mb-0.5">Cost position</Overline>
                <p className="text-caption text-ink-600">{currency}</p>
              </div>
            </div>
            {(() => {
              const cost = data.cost;
              const bars = [
                { label: "Committed", value: cost?.committed ?? 0 },
                { label: "Accrued", value: cost?.accrued ?? 0 },
                { label: "Invoiced", value: cost?.invoiced ?? 0 },
                { label: "Paid", value: cost?.paid ?? 0 },
              ];
              const max = Math.max(1, ...bars.map((b) => b.value));
              return (
                <div className="flex items-end gap-3 pt-2" style={{ height: 160 }}>
                  {bars.map((b) => (
                    <div key={b.label} className="flex flex-1 flex-col items-center gap-1">
                      <div
                        className="w-full rounded-t bg-primary/70"
                        style={{ height: `${(b.value / max) * 120}px` }}
                        title={`${b.label}: ${b.value}`}
                      />
                      <span className="text-caption text-ink-600">{b.label}</span>
                    </div>
                  ))}
                </div>
              );
            })()}
          </Card>
        </Reveal>
      </div>

      <div className="grid gap-4 xl:grid-cols-2">
        <Reveal delay={0.3}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("packages.title")}</Overline>
            {packages.length === 0 ? (
              <EmptyState title={t("packages.noData")} />
            ) : (
              <PackageProgress items={packages} plannedLabel={t("packages.planned")} />
            )}
          </Card>
        </Reveal>
        <Reveal delay={0.35}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("pipeline.title")}</Overline>
            <EmptyState title={t("pipeline.noData")} />
          </Card>
        </Reveal>
      </div>

      <div className="grid gap-4 xl:grid-cols-1">
        <Reveal delay={0.4}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("needsYou.title")}</Overline>
            {(() => {
              const exceptions = exceptionSummaryQuery.data ?? [];
              const totalExceptions = exceptions.reduce((s, e) => s + e.count, 0);
              const pendingApprovals = backlogRows.length;
              const overdueApprovals = backlogRows.filter((r) => r.isOverdue).length;
              if (totalExceptions === 0 && pendingApprovals === 0) {
                return <EmptyState title={t("needsYou.noData")} />;
              }
              return (
                <div className="space-y-3">
                  {totalExceptions > 0 ? (
                    <div className="flex flex-wrap gap-2">
                      {exceptions.map((e) => (
                        <Chip key={`${e.severity}-${e.category}`} tone={e.severity === "critical" ? "danger" : "neutral"} marker={false}>
                          {e.category} · {e.severity}: {e.count}
                        </Chip>
                      ))}
                    </div>
                  ) : null}
                  {pendingApprovals > 0 ? (
                    <p className="text-ui text-foreground">
                      {t("kpi.approvals")}: {pendingApprovals}
                      {overdueApprovals > 0 ? ` (${overdueApprovals} overdue)` : ""}
                    </p>
                  ) : null}
                </div>
              );
            })()}
          </Card>
        </Reveal>
      </div>
    </>
  );
}