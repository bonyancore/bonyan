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
import { Button } from "@/components/ui/button";
import { KpiTile } from "@/features/dashboard/kpi-tile";
import { PackageProgress } from "@/features/dashboard/package-progress";
import { useActiveProject } from "@/features/projects/active-project";
import { useAuthStore } from "@/features/auth/store";
import { getCashForecast } from "@/features/cash/api";
import { CashFlowChart } from "@/features/dashboard/cash-flow-chart";
import { tenantQueryKey } from "@/features/tenancy";
import { listApprovalBacklog } from "@/features/approvals/api";
import { listPurchaseOrders } from "@/features/purchase-orders/api";
import { listGoodsReceipts } from "@/features/goods-receipts/api";
import { listSupplierInvoices } from "@/features/supplier-invoices/api";
import { useQuery } from "@tanstack/react-query";
import {
  useProjectDashboard,
  useProjectKpiTrends,
  useTradeScorecard,
  useReportingExceptionSummary,
} from "@/features/reporting/queries";
import { resolveErrorKey } from "@/lib/api/errors";

export default function HomePage() {
  const nav = useTranslations("nav");
  const t = useTranslations("dashboard");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const format = useFormatter();
  const { activeProject, activeProjectId } = useActiveProject();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);

  const dashboardQuery = useProjectDashboard(activeProjectId ?? undefined);
  const scorecardQuery = useTradeScorecard(activeProjectId ?? undefined);
  const exceptionSummaryQuery = useReportingExceptionSummary(activeProjectId ?? undefined);
  const trendsQuery = useProjectKpiTrends(activeProjectId ?? undefined);
  const pipelinePoQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "pipeline-po", activeProjectId ?? ""),
    queryFn: async ({ signal }) =>
      (await listPurchaseOrders(activeProjectId!, { pageSize: 200 }, signal)).data,
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 60 * 1000,
  });
  const pipelineReceiptsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "pipeline-receipts", activeProjectId ?? ""),
    queryFn: ({ signal }) =>
      listGoodsReceipts({ projectId: activeProjectId!, pageSize: 200 }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 60 * 1000,
  });
  const pipelineInvoicesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "pipeline-invoices", activeProjectId ?? ""),
    queryFn: ({ signal }) =>
      listSupplierInvoices({ projectId: activeProjectId!, pageSize: 200 }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 60 * 1000,
  });
  const cashForecastQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash-forecast", activeProjectId ?? ""),
    queryFn: ({ signal }) => getCashForecast({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 60 * 1000,
  });
  const backlogQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-backlog", activeProjectId ?? "portfolio"),
    queryFn: ({ signal }) => listApprovalBacklog(activeProjectId ? { projectId: activeProjectId } : undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 30 * 1000,
  });


  const exceptionRows = exceptionSummaryQuery.data ?? [];
  const totalExceptions = exceptionRows.reduce((s, e) => s + e.count, 0);
  const backlogRows = backlogQuery.data ?? [];
  const approvalsOpen = backlogQuery.isSuccess ? backlogRows.length : 0;
  const approvalsOverdue = backlogQuery.isSuccess
    ? backlogRows.filter((r) => r.isOverdue).length
    : 0;

  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <EmptyState
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
          nextStep={{ label: nav("projects"), href: "/projects" }}
        />
        <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
          <KpiTile
            order={0}
            label={t("kpi.approvals")}
            value={<span className="num">{approvalsOpen}</span>}
            note={
              <Chip tone="danger">
                {t("note.overdue", { count: approvalsOverdue })}
              </Chip>
            }
            trend={[]}
            href="/system/approvals"
          />
          <KpiTile
            order={1}
            label={t("kpi.exceptions")}
            value={<span className="num">{totalExceptions}</span>}
            note={
              <Chip tone="neutral" marker={false}>
                {t("note.exceptions", { count: totalExceptions })}
              </Chip>
            }
            trend={[]}
            href="/reporting/exceptions"
          />
        </div>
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

  const packages = (scorecardQuery.data ?? []).map((row) => ({
    name: [row.nameAr ?? row.code ?? row.workPackageId, row.zoneName ?? row.zoneCode]
      .filter(Boolean)
      .join(" — "),
    actual: (row.actualPct ?? 0) * 100,
    planned: (row.plannedPct ?? 0) * 100,
    cpi: row.cost?.cpi ?? null,
    spi: row.cost?.spi ?? null,
    status: row.status,
  }));
  const pendingApprovals = backlogRows.length;
  const overdueApprovals = backlogRows.filter((r) => r.isOverdue).length;

  const points = Math.round((progressActual - progressPlanned) * 100);
  const trends = trendsQuery.data?.series;

  const poItems = pipelinePoQuery.data?.items ?? [];
  const receivedPoIds = new Set(
    (pipelineReceiptsQuery.data?.items ?? [])
      .filter((r) => r.status !== "cancelled" && r.status !== "reversed")
      .map((r) => r.purchaseOrderId),
  );
  const invoicedPoIds = new Set(
    (pipelineInvoicesQuery.data?.items ?? [])
      .filter((i) => i.status !== "cancelled" && i.status !== "reversed")
      .map((i) => i.purchaseOrderId),
  );
  const pipelineCounts = { requested: 0, ordered: 0, delivered: 0, invoiced: 0 };
  for (const po of poItems) {
    if (po.status === "cancelled") continue;
    if (invoicedPoIds.has(po.id)) pipelineCounts.invoiced += 1;
    else if (receivedPoIds.has(po.id)) pipelineCounts.delivered += 1;
    else if (po.status === "draft" || po.status === "pending_approval") pipelineCounts.requested += 1;
    else pipelineCounts.ordered += 1;
  }
  const pipelineStages = [
    { key: "requested", color: "bg-sand-500" },
    { key: "ordered", color: "bg-info-700" },
    { key: "delivered", color: "bg-primary" },
    { key: "invoiced", color: "bg-ok-600" },
  ] as const;
  const pipelineMax = Math.max(1, ...Object.values(pipelineCounts));
  const pipelineLoading =
    pipelinePoQuery.isLoading || pipelineReceiptsQuery.isLoading || pipelineInvoicesQuery.isLoading;
  const pipelineError =
    pipelinePoQuery.error ?? pipelineReceiptsQuery.error ?? pipelineInvoicesQuery.error;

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
          trend={trends?.committed ?? []}
          href="/procurement/purchase-orders"
        />
        <KpiTile
          order={1}
          label={t("kpi.progress")}
          href={activeProjectId ? `/projects/${activeProjectId}/work-packages` : undefined}
          value={
            <span className="num">{format.number(progressActual, "percent")}</span>
          }
          note={<Chip tone="ok">{t("note.ahead", { points })}</Chip>}
          trend={[]}
        />
        <KpiTile
          order={2}
          label={t("kpi.cash")}
          value={<Money value={cashValue} currency={currency} compact />}
          note={
            <Chip tone="neutral" marker={false}>
              {t("note.deficit", { count: cashForecastQuery.data?.deficitWeeks ?? 0 })}
            </Chip>
          }
          trend={trends?.paid ?? []}
          href="/cash/payables"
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
          trend={trends?.approvals ?? []}
          href="/system/approvals"
        />
      </div>

      <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
        <KpiTile
          order={4}
          label={t("kpi.accrued")}
          value={<Money value={data.cost?.accrued ?? 0} currency={currency} compact />}
          note={<Chip tone="neutral" marker={false}><Money value={(data.cost?.committed ?? 0) - (data.cost?.accrued ?? 0)} currency={currency} compact /></Chip>}
          trend={[]}
          href="/procurement/goods-receipts"
        />
        <KpiTile
          order={5}
          label={t("kpi.invoiced")}
          value={<Money value={data.cost?.invoiced ?? 0} currency={currency} compact />}
          note={<Chip tone="neutral" marker={false}><Money value={(data.cost?.accrued ?? 0) - (data.cost?.invoiced ?? 0)} currency={currency} compact /></Chip>}
          trend={[]}
          href="/procurement/supplier-invoices"
        />
        <KpiTile
          order={6}
          label={t("kpi.outstanding")}
          value={<Money value={(data.cost?.invoiced ?? 0) - (data.cost?.paid ?? 0)} currency={currency} compact />}
          note={<Chip tone="neutral" marker={false}><Money value={data.cost?.paid ?? 0} currency={currency} compact /></Chip>}
          trend={[]}
          href="/cash/forecast"
        />
        <KpiTile
          order={7}
          label={t("kpi.cashForecast")}
          value={<Money value={cashForecastQuery.data?.lowestBalance ?? 0} currency={currency} compact />}
          note={
            <Chip tone={cashForecastQuery.data?.deficitWeeks ? "danger" : "ok"}>
              {t("note.deficit", { count: cashForecastQuery.data?.deficitWeeks ?? 0 })}
            </Chip>
          }
          trend={[]}
        />
      </div>

      <Reveal delay={0.2}>
        <Card className="flex h-full flex-col gap-5 p-5">
            <div className="flex items-center gap-4">
              <div>
                <Overline className="mb-0.5">{t("cashFlow.title")}</Overline>
                <p className="text-caption text-ink-600">{t("cashFlow.unit")}</p>
              </div>
            </div>
            {cashForecastQuery.isLoading ? (
              <Card className="h-48 animate-pulse" />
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
            ) : cashForecastQuery.data && cashForecastQuery.data.positions.length > 0 ? (
              <CashFlowChart
                points={cashForecastQuery.data.positions.map((p) => ({
                  label: `W${p.weekNumber}`,
                  value: p.closingBalance,
                  valueText: `${format.number(p.closingBalance, "integer")} ${currency}`,
                  description: `Week ${p.weekNumber}`,
                }))}
              />
            ) : (
              <EmptyState
                title={t("cashFlow.noData")}
                nextStep={{ label: nav("procurement"), href: "/procurement/purchase-orders" }}
              />
            )}
          </Card>
      </Reveal>

      <div className="grid gap-4 xl:grid-cols-2">
        <Reveal delay={0.3}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("packages.title")}</Overline>
            {scorecardQuery.isLoading ? (
              <Card className="h-32 animate-pulse" />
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
                nextStep={{ label: nav("projects"), href: "/projects" }}
              />
            ) : (
              <PackageProgress items={packages} plannedLabel={t("packages.planned")} />
            )}
          </Card>
        </Reveal>
        <Reveal delay={0.35}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("pipeline.title")}</Overline>
            {pipelineLoading ? (
              <Card className="h-32 animate-pulse" />
            ) : pipelineError ? (
              <InfoBanner
                tone="danger"
                action={
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      pipelinePoQuery.refetch();
                      pipelineReceiptsQuery.refetch();
                      pipelineInvoicesQuery.refetch();
                    }}
                  >
                    {tCommon("retry")}
                  </Button>
                }
              >
                {tErrors(resolveErrorKey(pipelineError))}
              </InfoBanner>
            ) : Object.values(pipelineCounts).every((count) => count === 0) ? (
              <EmptyState
                title={t("pipeline.noData")}
                nextStep={{ label: nav("procurement"), href: "/procurement/purchase-orders" }}
              />
            ) : (
              <ul className="flex flex-col gap-5">
                {pipelineStages.map(({ key, color }) => (
                  <li key={key} className="flex items-center gap-4">
                    <span className="w-24 shrink-0 text-ui font-semibold">
                      {t(`pipeline.${key}`)}
                    </span>
                    <span className="h-2.5 flex-1 overflow-hidden rounded-[2px] bg-track">
                      <i
                        className={`block h-full ${color}`}
                        style={{ width: `${(pipelineCounts[key] / pipelineMax) * 100}%` }}
                      />
                    </span>
                    <span className="num w-6 text-end text-ui font-semibold">
                      {pipelineCounts[key]}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </Reveal>
      </div>

      <div className="grid gap-4 xl:grid-cols-1">
        <Reveal delay={0.4}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("needsYou.title")}</Overline>
            {exceptionSummaryQuery.isLoading || backlogQuery.isLoading ? (
              <Card className="h-24 animate-pulse" />
            ) : exceptionSummaryQuery.isError || backlogQuery.isError ? (
              <InfoBanner
                tone="danger"
                action={
                  <Button size="sm" variant="outline" onClick={() => { exceptionSummaryQuery.refetch(); backlogQuery.refetch(); }}>
                    {tCommon("retry")}
                  </Button>
                }
              >
                {tErrors(resolveErrorKey(exceptionSummaryQuery.error ?? backlogQuery.error))}
              </InfoBanner>
            ) : totalExceptions === 0 && pendingApprovals === 0 ? (
              <EmptyState title={t("needsYou.noData")} />
            ) : (
              <div className="space-y-3">
                {totalExceptions > 0 ? (
                  <div className="flex flex-wrap gap-2">
                    {exceptionRows.map((e) => (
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
            )}
          </Card>
        </Reveal>
      </div>
    </>
  );
}