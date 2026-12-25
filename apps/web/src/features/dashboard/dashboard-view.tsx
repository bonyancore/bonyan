"use client";

import { useQuery } from "@tanstack/react-query";
import { CheckCircle2 } from "lucide-react";
import { useLocale, useFormatter, useTranslations } from "next-intl";
import type { StatusBadgeTone } from "@/components/data-display/status-badge";
import { StatusBadge } from "@/components/data-display/status-badge";
import { FinancialMetric, type FinancialMetricTone } from "@/components/data-display/financial-metric";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatTile } from "@/components/ui/stat-tile";
import { PERMISSIONS } from "@/features/authorization";
import { useCan, useCanAny } from "@/features/authorization/hooks/use-can";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectDetails } from "@/features/projects/queries";
import { projectStatusTone } from "@/features/projects/status";
import { useAuthStore } from "@/features/auth/store";
import { getCashForecast } from "@/features/cash/api";
import { listApprovalBacklog } from "@/features/approvals/api";

import { tenantQueryKey } from "@/features/tenancy";
import {
  useProjectDashboard,
  useTradeScorecard,
  useReportingExceptionSummary,
} from "@/features/reporting/queries";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue } from "@/lib/format";
import dynamic from "next/dynamic";
import { Link } from "@/i18n/navigation";
const CashFlowChart = dynamic(() => import("./cash-flow-chart").then((m) => m.CashFlowChart), {
  ssr: false,
  loading: () => <div className="h-48 animate-pulse rounded bg-sand-200" />,
});
import { PackageProgress } from "./package-progress";
import {
  attentionPackages,
  financialMeasures,
  packageRows,
  progressHealth,
} from "./model";

const METRIC_TONE: FinancialMetricTone = "default";

const PROJECT_STATUS_KEYS = [
  "DRAFT",
  "SETUP",
  "ACTIVE",
  "ON_HOLD",
  "CLOSING",
  "CLOSED",
  "CANCELLED",
] as const;
type ProjectStatusKey = (typeof PROJECT_STATUS_KEYS)[number];
const isProjectStatusKey = (value: string): value is ProjectStatusKey =>
  (PROJECT_STATUS_KEYS as readonly string[]).includes(value);

export default function HomePage() {
  const nav = useTranslations("nav");
  const t = useTranslations("dashboard");
  const tStatus = useTranslations("projectStatus");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const format = useFormatter();
  const locale = useLocale();
  const { activeProject, activeProjectId, projects = [] } = useActiveProject();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const canProjectView = useCan("core.project.view");
  const canCostBudgetView = useCan(PERMISSIONS.COST_BUDGET_VIEW);
  const canPoView = useCan(PERMISSIONS.PROCUREMENT_PO_VIEW);
  const canGrView = useCan(PERMISSIONS.GOODS_RECEIPT_VIEW);
  const canSiView = useCan(PERMISSIONS.SUPPLIER_INVOICE_VIEW);
  const canPayableView = useCan(PERMISSIONS.CASH_PAYABLE_VIEW);
  const canApprovalView = useCanAny([
    PERMISSIONS.APPROVAL_DECIDE,
    PERMISSIONS.APPROVAL_VIEW_ALL,
    PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW,
    PERMISSIONS.APPROVAL_POLICY_VIEW,
  ]);
  const canExceptionView = useCan(PERMISSIONS.REPORTING_EXCEPTION_VIEW);
  const canAccessDestination = (href: string) => {
    switch (href) {
      case `/projects/${activeProjectId}/work-packages`:
      case "/projects":
        return canProjectView;
      case "/cost/earned-value":
      case "/cost/budgets":
        return canCostBudgetView;
      case "/procurement/purchase-orders":
        return canPoView;
      case "/procurement/goods-receipts":
        return canGrView;
      case "/procurement/supplier-invoices":
        return canSiView;
      case "/cash/payables":
        return canPayableView;
      case "/system/approvals":
        return canApprovalView;
      case "/reporting/exceptions":
        return canExceptionView;
      default:
        return true;
    }
  };

  const dashboardQuery = useProjectDashboard(activeProjectId ?? undefined);
  const projectDetailsQuery = useProjectDetails(activeProjectId ?? undefined);
  const scorecardQuery = useTradeScorecard(activeProjectId ?? undefined);
  const exceptionSummaryQuery = useReportingExceptionSummary(activeProjectId ?? undefined);
  const cashForecastQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash-forecast", activeProjectId ?? ""),
    queryFn: ({ signal }) => getCashForecast({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 60 * 1000,
  });
  const backlogQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-backlog", activeProjectId ?? "portfolio"),
    queryFn: ({ signal }) =>
      listApprovalBacklog(activeProjectId ? { projectId: activeProjectId } : undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 30 * 1000,
  });

  const exceptionRows = exceptionSummaryQuery.data ?? [];
  const totalExceptions = exceptionSummaryQuery.isSuccess
    ? exceptionRows.reduce((sum, e) => sum + e.count, 0)
    : null;
  const backlogRows = backlogQuery.data ?? [];
  const approvalsOpen = backlogQuery.isSuccess ? backlogRows.length : null;
  const approvalsOverdue = backlogQuery.isSuccess
    ? backlogRows.filter((r) => r.isOverdue).length
    : 0;

  if (!activeProjectId) {
    return (
      <>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[
            { label: nav("home"), href: "/dashboard" },
            { label: nav("projects"), href: "/projects" },
            { label: activeProject?.nameEn ?? activeProject?.nameAr ?? t("title") },
          ]}
        />
        <EmptyState
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
          nextStep={
            canAccessDestination("/projects") ? { label: nav("projects"), href: "/projects" } : undefined
          }
        />
        <div className="grid gap-4 sm:grid-cols-2">
          <StatTile
            label={t("attention.approvals")}
            value={<span className="num">{approvalsOpen ?? "—"}</span>}
            hint={
              approvalsOpen === null
                ? t("finance.unavailable")
                : t("attention.overdue", { count: approvalsOverdue })
            }
            tone={approvalsOverdue > 0 ? "danger" : "default"}
          />
          <StatTile
            label={t("attention.exceptions")}
            value={<span className="num">{totalExceptions ?? "—"}</span>}
            hint={
              totalExceptions === null
                ? t("finance.unavailable")
                : t("attention.exceptionsCount", { count: totalExceptions })
            }
          />
        </div>
      </>
    );
  }

  if (dashboardQuery.isLoading) {
    return (
      <>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[
            { label: nav("home"), href: "/dashboard" },
            { label: nav("projects"), href: "/projects" },
            { label: activeProject?.nameEn ?? activeProject?.nameAr ?? t("title") },
          ]}
        />
        <Card className="h-48 animate-pulse" />
        <Card className="h-40 animate-pulse" />
        <div className="grid gap-4 xl:grid-cols-2">
          <Card className="h-56 animate-pulse" />
          <Card className="h-56 animate-pulse" />
        </div>
      </>
    );
  }

  if (dashboardQuery.isError) {
    return (
      <>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[
            { label: nav("home"), href: "/dashboard" },
            { label: nav("projects"), href: "/projects" },
            { label: activeProject?.nameEn ?? activeProject?.nameAr ?? t("title") },
          ]}
        />
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => dashboardQuery.refetch()}>
              {tCommon("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(dashboardQuery.error))}
        </InfoBanner>
      </>
    );
  }

  const data = dashboardQuery.data!;
  const currency = data.cost?.currency || activeProject?.contractCurrency || "EGP";
  const dateText = formatDateValue(data.asOf, { locale });
  const health = progressHealth(data.actualPct, data.plannedPct);
  const measures = financialMeasures(data.cost);
  const packages = packageRows(scorecardQuery.data ?? []);
  const riskPackages = attentionPackages(packages);
  const attentionLoading =
    exceptionSummaryQuery.isLoading || backlogQuery.isLoading || scorecardQuery.isLoading;
  const attentionError =
    exceptionSummaryQuery.error ?? backlogQuery.error ?? scorecardQuery.error;
  const hasAttention =
    (totalExceptions ?? 0) > 0 || (approvalsOpen ?? 0) > 0 || riskPackages.length > 0;

  const healthTone: StatusBadgeTone =
    health.state === "ahead"
      ? "ok"
      : health.state === "behind"
        ? "warn"
        : health.state === "on_track"
          ? "info"
          : "neutral";
  const healthLabel =
    health.state === "ahead"
      ? t("progress.ahead", { points: health.deltaPoints ?? 0 })
      : health.state === "behind"
        ? t("progress.behind", { points: Math.abs(health.deltaPoints ?? 0) })
        : health.state === "on_track"
          ? t("progress.onTrack")
          : t("finance.unavailable");

  const actualText =
    data.actualPct == null ? t("finance.unavailable") : format.number(data.actualPct, "percent");
  const plannedText =
    data.plannedPct == null ? t("finance.unavailable") : format.number(data.plannedPct, "percent");
  const actualWidth = Math.max(0, Math.min(100, (data.actualPct ?? 0) * 100));
  const plannedPosition =
    data.plannedPct == null ? null : Math.max(0, Math.min(100, data.plannedPct * 100));

  const pipelineCounts = data.procurementPipeline ?? {
    requested: 0,
    ordered: 0,
    delivered: 0,
    invoiced: 0,
  };
  const pipeline = { counts: pipelineCounts };
  const pipelineStages = [
    { key: "requested", color: "bg-sand-500" },
    { key: "ordered", color: "bg-info-700" },
    { key: "delivered", color: "bg-primary" },
    { key: "invoiced", color: "bg-ok-600" },
  ] as const;
  const pipelineMax = Math.max(1, ...Object.values(pipelineCounts));

  const cashPoints = (cashForecastQuery.data?.positions ?? []).map((p) => ({
    label: `W${p.weekNumber}`,
    value: p.closingBalance,
    valueText: `${format.number(p.closingBalance, "integer")} ${currency}`,
    description: `Week ${p.weekNumber}`,
  }));

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("projects"), href: "/projects" },
          { label: activeProject?.nameEn ?? activeProject?.nameAr ?? t("title") },
        ]}
      />

      {(() => {
        const focusItems: Array<{
          key: string;
          title: string;
          subtitle: string;
          cta: string;
          href: string;
        }> = [];
        if (approvalsOpen && approvalsOpen > 0 && canAccessDestination("/system/approvals")) {
          focusItems.push({
            key: "approvals",
            title: t("calm.approvalsTitle", { count: approvalsOpen }),
            subtitle: t("attention.overdue", { count: approvalsOverdue }),
            cta: t("calm.reviewAndApprove"),
            href: "/system/approvals",
          });
        }
        if (totalExceptions && totalExceptions > 0 && canAccessDestination("/reporting/exceptions")) {
          focusItems.push({
            key: "exceptions",
            title: t("calm.exceptionsTitle", { count: totalExceptions }),
            subtitle: t("attention.exceptionsCount", { count: totalExceptions }),
            cta: t("calm.openExceptions"),
            href: "/reporting/exceptions",
          });
        }
        if ((data.tradesLate > 0 || data.tradesAtRisk > 0) && canAccessDestination(`/projects/${activeProjectId}/work-packages`)) {
          focusItems.push({
            key: "trades",
            title: t("calm.tradesTitle", { count: data.tradesLate + data.tradesAtRisk }),
            subtitle: `${t("strip.tradesLate")}: ${data.tradesLate} · ${t("strip.tradesAtRisk")}: ${data.tradesAtRisk}`,
            cta: t("calm.openTrades"),
            href: `/projects/${activeProjectId}/work-packages`,
          });
        }
        const projectList = projects.length > 0 ? projects.slice(0, 3) : activeProject ? [activeProject] : [];

        return (
          <div className="grid gap-4 lg:grid-cols-[minmax(0,1.5fr)_minmax(0,1fr)] lg:items-start">
            <Card className="p-5 pb-2" aria-label={t("calm.needsYouTitle")}>
              <div className="mb-2 flex items-center gap-2.5">
                <h2 className="text-h2 font-semibold text-foreground">{t("calm.needsYouTitle")}</h2>
                <span className="num rounded-sm bg-sand-200 px-2 py-0.5 text-xs font-semibold text-ink-700">
                  {focusItems.length}
                </span>
                <span className="ms-auto hidden text-caption text-muted-foreground sm:inline">
                  {t("calm.needsYouSubtitle")}
                </span>
              </div>
              {focusItems.length === 0 ? (
                <p className="border-t py-4 text-caption text-muted-foreground">{t("calm.allClear")}</p>
              ) : (
                <div>
                  {focusItems.map((item, idx) => (
                    <div
                      key={item.key}
                      className={`grid grid-cols-[44px_minmax(0,1fr)_auto] items-center gap-3 py-3.5 ${
                        idx === 0 ? "border-t-2 border-ink-900" : "border-t border-border"
                      }`}
                    >
                      <span
                        className={`num text-2xl font-semibold leading-none ${
                          idx === 0 ? "text-primary" : "text-ink-600"
                        }`}
                      >
                        {String(idx + 1).padStart(2, "0")}
                      </span>
                      <div className="min-w-0">
                        <p className="truncate text-ui font-semibold text-foreground">{item.title}</p>
                        <p className="truncate text-caption text-ink-700">{item.subtitle}</p>
                      </div>
                      <Link
                        href={item.href}
                        className={`inline-flex h-9 items-center rounded-md px-3.5 text-caption font-semibold whitespace-nowrap transition-colors ${
                          idx === 0
                            ? "bg-primary text-primary-foreground hover:bg-steel-900"
                            : "border border-primary text-primary hover:bg-accent"
                        }`}
                      >
                        {item.cta}
                      </Link>
                    </div>
                  ))}
                </div>
              )}
            </Card>

            <Card className="p-5" aria-label={t("calm.myProjectsTitle")}>
              <div className="mb-2 flex items-center gap-2.5">
                <h2 className="text-h2 font-semibold text-foreground">{t("calm.myProjectsTitle")}</h2>
                {canAccessDestination("/projects") ? (
                  <Link href="/projects" className="ms-auto text-caption font-semibold text-primary hover:underline">
                    {t("calm.viewAll")}
                  </Link>
                ) : null}
              </div>
              <div className="divide-y">
                {projectList.map((proj) => (
                  <Link
                    key={proj.id}
                    href={`/projects/${proj.id}`}
                    className="flex items-center gap-3 py-3 transition-colors hover:bg-hover"
                  >
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-ui font-semibold text-foreground">
                        {locale === "ar" ? proj.nameAr : (proj.nameEn ?? proj.nameAr)}
                      </p>
                      <p className="num text-caption text-ink-600">{proj.code ?? ""}</p>
                    </div>
                  </Link>
                ))}
              </div>
            </Card>
          </div>
        );
      })()}

      {/* Command strip: project identity, progress against plan, and trade health. */}
      <section
        aria-label={t("strip.label", { name: data.nameAr })}
        className="rounded-lg bg-ink-950 text-white shadow-hair"
      >
        <div className="grid gap-6 p-5 sm:p-6 lg:grid-cols-[minmax(0,1fr)_minmax(300px,420px)] lg:items-end">
          <div className="flex min-w-0 flex-col gap-3">
            <div className="flex flex-wrap items-center gap-2">
              <span className="num rounded-sm bg-white/10 px-2 py-0.5 text-caption font-semibold text-amber-500">
                {data.code}
              </span>
              <StatusBadge
                tone={projectStatusTone(data.status)}
                label={isProjectStatusKey(data.status) ? tStatus(data.status) : data.status}
              />
            </div>
            <div>
              <p className="text-caption text-ink-300">{t("strip.eyebrow")}</p>
              <h2 className="mt-1 text-h1 font-semibold text-white">{data.nameAr}</h2>
            </div>
            <dl className="flex flex-wrap items-center gap-x-6 gap-y-2 text-caption text-ink-300">
              <div className="flex items-center gap-1.5">
                <dt>{t("strip.asOf")}</dt>
                <dd className="num text-white">{dateText}</dd>
              </div>
              <div className="flex items-center gap-1.5">
                <dt>{t("strip.tradesLate")}</dt>
                <dd className={`num ${data.tradesLate > 0 ? "text-danger-100" : "text-white"}`}>
                  {data.tradesLate}
                </dd>
              </div>
              <div className="flex items-center gap-1.5">
                <dt>{t("strip.tradesAtRisk")}</dt>
                <dd className={`num ${data.tradesAtRisk > 0 ? "text-warn-100" : "text-white"}`}>
                  {data.tradesAtRisk}
                </dd>
              </div>
            </dl>
          </div>

          <div className="flex flex-col gap-3">
            <div className="flex items-end justify-between gap-4">
              <div>
                <p className="text-caption text-ink-300">{t("strip.actual")}</p>
                <p className="num text-h1 font-semibold text-white">{actualText}</p>
              </div>
              <div className="text-end">
                <p className="text-caption text-ink-300">{t("strip.planned")}</p>
                <p className="num text-h2 font-semibold text-white">{plannedText}</p>
              </div>
            </div>
            <div
              role="img"
              aria-label={t("strip.progressAria", { actual: actualText, planned: plannedText })}
              className="relative h-2 rounded-[2px] bg-white/15"
            >
              {data.actualPct != null ? (
                <i
                  className="absolute inset-y-0 start-0 rounded-[2px] bg-amber-500"
                  style={{ width: `${actualWidth}%` }}
                />
              ) : null}
              {plannedPosition !== null ? (
                <i
                  className="absolute -inset-y-1 w-0.5 rounded-full bg-white"
                  style={{ insetInlineStart: `${plannedPosition}%` }}
                />
              ) : null}
            </div>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <StatusBadge tone={healthTone} label={healthLabel} />
              {canAccessDestination(`/projects/${activeProjectId}/work-packages`) ? (
                <Link
                  href={`/projects/${activeProjectId}/work-packages`}
                  className="text-caption font-medium text-ink-300 underline-offset-2 hover:text-white hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-amber-500"
                >
                  {t("strip.openPackages")}
                </Link>
              ) : (
                <span className="text-caption font-medium text-ink-500">{t("strip.openPackages")}</span>
              )}
            </div>
          </div>
        </div>
      </section>

      {/* Project context: authoritative contract metadata. */}
      {projectDetailsQuery.data?.data ? (
        <section aria-labelledby="context-heading" className="rounded-lg bg-card shadow-hair">
          <header className="border-b border-border px-5 py-4">
            <h2 id="context-heading" className="text-h2 font-semibold">
              {t("context.title")}
            </h2>
          </header>
          <dl className="grid gap-4 p-5 text-sm sm:grid-cols-2 lg:grid-cols-4">
            <div>
              <dt className="text-muted-foreground">{t("context.code")}</dt>
              <dd className="mt-1 font-mono font-medium">{projectDetailsQuery.data.data.code}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("context.type")}</dt>
              <dd className="mt-1 font-medium">{projectDetailsQuery.data.data.projectType}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("context.currency")}</dt>
              <dd className="mt-1 font-medium">{projectDetailsQuery.data.data.contractCurrency}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("context.status")}</dt>
              <dd className="mt-1 font-medium">{projectDetailsQuery.data.data.status}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("context.plannedStart")}</dt>
              <dd className="mt-1 font-medium">{projectDetailsQuery.data.data.plannedStartDate ?? "—"}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">{t("context.plannedEnd")}</dt>
              <dd className="mt-1 font-medium">{projectDetailsQuery.data.data.plannedEndDate ?? "—"}</dd>
            </div>
          </dl>
        </section>
      ) : null}

      {/* Financial position: separate named measures, each linked to its source view. */}
      <section aria-labelledby="finance-heading" className="rounded-lg bg-card shadow-hair">
        <header className="flex flex-wrap items-end justify-between gap-3 border-b border-border px-5 py-4">
          <div>
            <h2 id="finance-heading" className="text-h2 font-semibold">
              {t("finance.title")}
            </h2>
            <p className="mt-0.5 text-caption text-muted-foreground">
              {t("finance.subtitle", { currency, date: dateText })}
            </p>
          </div>
          {canAccessDestination("/cost/earned-value") ? (
            <Link
              href="/cost/earned-value"
              className="text-caption font-medium text-primary underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
            >
              {t("finance.openEarnedValue")}
            </Link>
          ) : null}
        </header>
        {data.cost ? (
          <div className="grid grid-cols-2 gap-px overflow-hidden rounded-b-lg bg-border sm:grid-cols-3 xl:grid-cols-5">
            {measures.map((measure) => {
              const tone: FinancialMetricTone =
                measure.key === "variance" && measure.value != null
                  ? measure.value > 0
                    ? "danger"
                    : measure.value < 0
                      ? "ok"
                      : METRIC_TONE
                  : METRIC_TONE;
              const hint =
                measure.key === "forecast"
                  ? t("finance.hints.forecast")
                  : measure.key === "variance"
                    ? t("finance.hints.variance")
                    : undefined;
              return (
                <FinancialMetric
                  key={measure.key}
                  className="bg-card"
                  label={t(`finance.measures.${measure.key}`)}
                  value={measure.value}
                  currency={currency}
                  kind={measure.kind}
                  hint={hint}
                  href={canAccessDestination(measure.href) ? measure.href : undefined}
                  unavailableLabel={t("finance.unavailable")}
                  tone={tone}
                />
              );
            })}
          </div>
        ) : (
          <div className="p-5">
            <InfoBanner tone="info" title={t("finance.hiddenTitle")}>
              {t("finance.hiddenBody")}
            </InfoBanner>
          </div>
        )}
      </section>

      <div className="grid gap-4 xl:grid-cols-2">
        {/* Needs attention: decisions, exceptions, and packages the backend flagged. */}
        <Card className="flex flex-col gap-4 p-5">
          <h2 className="text-h2 font-semibold">{t("attention.title")}</h2>
          {attentionLoading ? (
            <div className="flex flex-col gap-3">
              <div className="h-10 animate-pulse rounded bg-sand-200" />
              <div className="h-10 animate-pulse rounded bg-sand-200" />
            </div>
          ) : attentionError ? (
            <InfoBanner
              tone="danger"
              action={
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    exceptionSummaryQuery.refetch();
                    backlogQuery.refetch();
                    scorecardQuery.refetch();
                  }}
                >
                  {tCommon("retry")}
                </Button>
              }
            >
              {tErrors(resolveErrorKey(attentionError))}
            </InfoBanner>
          ) : !hasAttention ? (
            <p className="flex items-center gap-2 text-ui text-muted-foreground">
              <CheckCircle2 aria-hidden className="size-4 text-ok-600" />
              {t("attention.clear")}
            </p>
          ) : (
            <div className="flex flex-col gap-4">
              {(approvalsOpen ?? 0) > 0 ? (
                <div className="flex items-center justify-between gap-3">
                  <div className="min-w-0">
                    {canAccessDestination("/system/approvals") ? (
                      <Link
                        href="/system/approvals"
                        className="text-ui font-semibold underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                      >
                        {t("attention.approvals")}
                      </Link>
                    ) : (
                      <span className="text-ui font-semibold">{t("attention.approvals")}</span>
                    )}
                    <p className="text-caption text-muted-foreground">
                      {approvalsOverdue > 0
                        ? t("attention.overdue", { count: approvalsOverdue })
                        : t("attention.noneOverdue")}
                    </p>
                  </div>
                  <span className="num text-h2 font-semibold">{approvalsOpen}</span>
                </div>
              ) : null}

              {(totalExceptions ?? 0) > 0 ? (
                <div className="flex flex-col gap-2">
                  <div className="flex items-center justify-between gap-3">
                    {canAccessDestination("/reporting/exceptions") ? (
                      <Link
                        href="/reporting/exceptions"
                        className="text-ui font-semibold underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                      >
                        {t("attention.exceptions")}
                      </Link>
                    ) : (
                      <span className="text-ui font-semibold">{t("attention.exceptions")}</span>
                    )}
                    <span className="num text-h2 font-semibold">{totalExceptions}</span>
                  </div>
                  <div className="flex flex-wrap gap-2">
                    {exceptionRows.map((e) => (
                      <Chip
                        key={`${e.severity}-${e.category}`}
                        tone={e.severity === "critical" ? "danger" : "neutral"}
                        marker={false}
                      >
                        {e.category}: {e.count}
                      </Chip>
                    ))}
                  </div>
                </div>
              ) : null}

              {riskPackages.length > 0 ? (
                <div className="flex flex-col gap-2">
                  {canAccessDestination(`/projects/${activeProjectId}/work-packages`) ? (
                    <Link
                      href={`/projects/${activeProjectId}/work-packages`}
                      className="text-ui font-semibold underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                    >
                      {t("attention.packagesAtRisk")}
                    </Link>
                  ) : (
                    <span className="text-ui font-semibold">{t("attention.packagesAtRisk")}</span>
                  )}
                  <ul className="divide-y divide-border">
                    {riskPackages.slice(0, 5).map((pkg) => (
                      <li key={pkg.id} className="flex items-center justify-between gap-3 py-2">
                        <div className="min-w-0">
                                                      {canAccessDestination(`/projects/${activeProjectId}/work-packages`) ? (
                              <Link
                                href={`/projects/${activeProjectId}/work-packages`}
                                className="block truncate text-ui font-medium underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                              >
                                {pkg.name}
                              </Link>
                            ) : (
                              <span className="block truncate text-ui font-medium">{pkg.name}</span>
                            )}
                          <p className="text-caption text-muted-foreground">
                            <span className="num">
                              {pkg.actual == null
                                ? t("finance.unavailable")
                                : format.number(pkg.actual, "percent")}
                            </span>
                            {" / "}
                            <span className="num">
                              {pkg.planned == null
                                ? t("finance.unavailable")
                                : format.number(pkg.planned, "percent")}
                            </span>
                          </p>
                        </div>
                        <StatusBadge
                          tone={pkg.status === "late" ? "danger" : "warn"}
                          label={t(pkg.status === "late" ? "packageStatus.late" : "packageStatus.at_risk")}
                        />
                      </li>
                    ))}
                  </ul>
                </div>
              ) : null}
            </div>
          )}
        </Card>

        {/* Procurement pipeline: record counts only, with a caveat when sampled. */}
        <Card className="flex h-full flex-col gap-4 p-5">
          <h2 className="text-h2 font-semibold">{t("pipeline.title")}</h2>
          {Object.values(pipeline.counts).every((count) => count === 0) ? (
            <EmptyState
              title={t("pipeline.noData")}
              nextStep={
                canAccessDestination("/procurement/purchase-orders")
                  ? { label: nav("procurement"), href: "/procurement/purchase-orders" }
                  : undefined
              }
            />
          ) : (
            <>
              <ul className="flex flex-col gap-5">
                {pipelineStages.map(({ key, color }) => (
                  <li key={key} className="flex items-center gap-4">
                    <span className="w-24 shrink-0 text-ui font-semibold">
                      {t(`pipeline.${key}`)}
                    </span>
                    <span className="h-2.5 flex-1 overflow-hidden rounded-[2px] bg-track">
                      <i
                        className={`block h-full ${color}`}
                        style={{ width: `${(pipeline.counts[key] / pipelineMax) * 100}%` }}
                      />
                    </span>
                    <span className="num w-6 text-end text-ui font-semibold">
                      {pipeline.counts[key]}
                    </span>
                  </li>
                ))}
              </ul>
              <p className="text-caption text-muted-foreground">
                {t("pipeline.derived")}
              </p>
            </>
          )}
        </Card>
      </div>

      {/* Operational workflows: links to authoritative registers filtered by project. */}
      <section aria-labelledby="workflows-heading" className="rounded-lg bg-card shadow-hair">
        <header className="border-b border-border px-5 py-4">
          <h2 id="workflows-heading" className="text-h2 font-semibold">
            {t("workflows.title")}
          </h2>
          <p className="mt-0.5 text-caption text-muted-foreground">{t("workflows.subtitle")}</p>
        </header>
        <div className="grid gap-3 p-5 sm:grid-cols-2 lg:grid-cols-3">
          {[
            { href: "/site/requests", label: t("workflows.siteRequests") },
            { href: "/procurement/purchase-requests", label: t("workflows.purchaseRequests") },
            { href: "/procurement/rfqs", label: t("workflows.rfqs") },
            { href: "/procurement/goods-receipts", label: t("workflows.goodsReceipts") },
            { href: "/procurement/supplier-invoices", label: t("workflows.supplierInvoices") },
            { href: "/procurement/payment-batches", label: t("workflows.paymentBatches") },
            { href: "/cash/receivables", label: t("workflows.receivables") },
          { href: "/procurement", label: t("workflows.procurementWorkspace") },
          ].map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className="rounded-md border border-border bg-sand-50 px-4 py-3 text-ui font-medium transition-colors hover:bg-sand-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
            >
              {item.label}
            </Link>
          ))}
        </div>
      </section>

      {/* Unavailable metrics: explicit states for measures without authoritative endpoints. */}
      <section aria-labelledby="unavailable-heading" className="rounded-lg bg-card shadow-hair">
        <header className="border-b border-border px-5 py-4">
          <h2 id="unavailable-heading" className="text-h2 font-semibold">
            {t("unavailable.title")}
          </h2>
          <p className="mt-0.5 text-caption text-muted-foreground">{t("unavailable.body")}</p>
        </header>
        <ul className="grid gap-2 p-5 text-ui sm:grid-cols-2 lg:grid-cols-3">
          {[
            t("unavailable.projectManager"),
            t("unavailable.scheduleVariance"),
            t("unavailable.approvedVariations"),
            t("unavailable.retention"),
            t("unavailable.receivablesTotal"),
            t("unavailable.measurements"),
            t("unavailable.paymentApplications"),
            t("unavailable.certifiedAmounts"),
            t("unavailable.certificationVariance"),
            t("unavailable.procurementDependency"),
            t("unavailable.sourceRecord"),
            t("unavailable.currentStatus"),
            t("unavailable.reasonForAttention"),
            t("unavailable.impactUrgency"),
            t("unavailable.responsibleOwner"),
            t("unavailable.dueDateSla"),
            t("unavailable.nextPermittedAction"),
          ].map((label) => (
            <li key={label} className="flex items-center justify-between gap-3 rounded-md border border-border bg-sand-50 px-4 py-2">
              <span>{label}</span>
              <span className="text-caption text-muted-foreground">{t("finance.unavailable")}</span>
            </li>
          ))}
        </ul>
      </section>

      <div className="grid gap-4 xl:grid-cols-2">
        <Card className="flex h-full flex-col gap-4 p-5">
          <Overline className="mb-0">{t("packages.title")}</Overline>
          {scorecardQuery.isLoading ? (
            <div className="h-32 animate-pulse rounded bg-sand-200" />
          ) : scorecardQuery.isError ? (
            <InfoBanner
              tone="danger"
              action={
                <Button size="sm" variant="outline" onClick={() => scorecardQuery.refetch()}>
                  {tCommon("retry")}
                </Button>
              }
            >
              {tErrors(resolveErrorKey(scorecardQuery.error))}
            </InfoBanner>
          ) : packages.length === 0 ? (
            <EmptyState
              title={t("packages.noData")}
              nextStep={
                canAccessDestination("/projects") ? { label: nav("projects"), href: "/projects" } : undefined
              }
            />
          ) : (
            <PackageProgress
              items={packages.map((pkg) => ({
                name: pkg.name,
                actual: pkg.actual == null ? null : pkg.actual * 100,
                planned: pkg.planned == null ? null : pkg.planned * 100,
                cpi: pkg.cpi,
                spi: pkg.spi,
              }))}
              plannedLabel={t("packages.planned")}
              unavailableLabel={t("finance.unavailable")}
            />
          )}
        </Card>

        <Card className="flex h-full flex-col gap-4 p-5">
          <div>
            <Overline className="mb-0.5">{t("cashFlow.title")}</Overline>
            <p className="text-caption text-ink-600">{t("cashFlow.unit")}</p>
          </div>
          {cashForecastQuery.isLoading ? (
            <div className="h-48 animate-pulse rounded bg-sand-200" />
          ) : cashForecastQuery.isError ? (
            <InfoBanner
              tone="danger"
              action={
                <Button size="sm" variant="outline" onClick={() => cashForecastQuery.refetch()}>
                  {tCommon("retry")}
                </Button>
              }
            >
              {tErrors(resolveErrorKey(cashForecastQuery.error))}
            </InfoBanner>
          ) : cashPoints.length > 0 ? (
            <CashFlowChart points={cashPoints} />
          ) : (
            <EmptyState
              title={t("cashFlow.noData")}
              nextStep={
                canAccessDestination("/procurement/purchase-orders")
                  ? { label: nav("procurement"), href: "/procurement/purchase-orders" }
                  : undefined
              }
            />
          )}
        </Card>
      </div>
    </>
  );
}
