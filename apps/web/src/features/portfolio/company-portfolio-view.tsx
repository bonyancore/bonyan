"use client";

import { useEffect, useState } from "react";
import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Card, Overline } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { EmptyState } from "@/components/ui/empty-state";
import { StatTile } from "@/components/ui/stat-tile";
import { Button } from "@/components/ui/button";
import { useCompanyPortfolio } from "@/features/reporting/queries";
import { useCan } from "@/features/authorization/hooks/use-can";
import { cn } from "@/lib/utils";
import { PERMISSIONS } from "@/features/authorization";

export default function CompanyPortfolioView() {
  const t = useTranslations("portfolio");
  const nav = useTranslations("nav");
  const canView = useCan(PERMISSIONS.REPORTING_PORTFOLIO_VIEW);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(() => {
    if (typeof window === "undefined") return "";
    try {
      return window.localStorage.getItem("portfolio.search") ?? "";
    } catch {
      return "";
    }
  });
  const [period, setPeriod] = useState(() => {
    if (typeof window === "undefined") return "month";
    try {
      return window.localStorage.getItem("portfolio.period") ?? "month";
    } catch {
      return "month";
    }
  });

  // Persist filters.
  useEffect(() => {
    try {
      window.localStorage.setItem("portfolio.period", period);
      window.localStorage.setItem("portfolio.search", search);
    } catch {
      // ignore
    }
  }, [period, search]);

  const query = useCompanyPortfolio({
    period,
    search: search || undefined,
    page,
    pageSize: 20,
  });

  if (!canView) {
    return (
      <EmptyState
        title={t("noAccessTitle")}
        description={t("noAccessBody")}
      />
    );
  }

  if (query.isLoading) {
    return (
      <div className="flex flex-col gap-6 p-6">
        <PageHeader title={t("title")} />
        <div className="grid grid-cols-2 gap-4 md:grid-cols-4">
          {Array.from({ length: 8 }).map((_, i) => (
            <Card key={i} className="h-20 animate-pulse" />
          ))}
        </div>
        <Card className="h-40 animate-pulse" />
      </div>
    );
  }

  if (query.isError || !query.data) {
    return (
      <div className="flex flex-col gap-6 p-6">
        <PageHeader title={t("title")} />
        <EmptyState
          title={t("errorTitle")}
          description={t("errorBody")}
        />
        <Button variant="outline" onClick={() => query.refetch()}>
          {t("retry")}
        </Button>
      </div>
    );
  }

  const data = query.data;
  const summary = data.summary;
  const health = data.projectHealth;
  const finance = data.financialOverview;
  const queue = data.workQueue;
  const projects = data.projects;

  return (
    <div className="flex flex-col gap-6 p-6">
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle", { from: data.period.from, to: data.period.to })}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title") },
        ]}
        actions={
          <Link href="/projects" className="text-caption font-medium text-primary hover:underline">
            {t("viewProjects")}
          </Link>
        }
      />

      <div className="flex flex-wrap items-center gap-3">
        <select
          value={period}
          onChange={(e) => {
            setPeriod(e.target.value);
            setPage(1);
          }}
          className="rounded border px-2 py-1"
        >
          <option value="week">{t("periodWeek")}</option>
          <option value="month">{t("periodMonth")}</option>
          <option value="quarter">{t("periodQuarter")}</option>
          <option value="year">{t("periodYear")}</option>
        </select>
        <input
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          placeholder={t("searchPlaceholder")}
          className="rounded border px-2 py-1"
        />
        <Button variant="outline" onClick={() => query.refetch()}>
          {t("refresh")}
        </Button>
      </div>

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile label={t("totalProjects")} value={summary.totalProjects} />
        <StatTile label={t("activeProjects")} value={summary.activeProjects} tone="ok" />
        <StatTile label={t("delayedProjects")} value={summary.delayedProjects} tone="warn" />
        <StatTile label={t("attentionProjects")} value={summary.attentionProjects} tone="warn" />
      </div>

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile label={t("completedProjects")} value={summary.completedProjects} />
        <StatTile label={t("pendingApprovals")} value={summary.pendingApprovals} />
        <StatTile label={t("openExceptions")} value={summary.openExceptions} />
        <StatTile label={t("criticalExceptions")} value={summary.criticalExceptions} tone="danger" />
      </div>

      <Card className="space-y-3 p-4">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <Overline>{t("projectHealth")}</Overline>
          <Link href="/projects" className="text-caption font-medium text-primary hover:underline">
            {t("viewProjects")}
          </Link>
        </div>
        {(() => {
          const segments = [
            { key: "healthy", label: t("healthy"), count: Number(health.healthy) || 0, className: "bg-ok-600" },
            { key: "attention", label: t("attention"), count: Number(health.attention) || 0, className: "bg-warn-700" },
            { key: "critical", label: t("critical"), count: Number(health.critical) || 0, className: "bg-danger-700" },
            { key: "notAssessed", label: t("notAssessed"), count: Number(health.notAssessed) || 0, className: "bg-sand-400" },
          ];
          const total = segments.reduce((sum, s) => sum + s.count, 0);
          return (
            <>
              <div
                role="img"
                aria-label={segments
                  .map((s) => `${s.label}: ${s.count}`)
                  .join(", ")}
                className="flex h-2.5 w-full overflow-hidden rounded-full bg-sand-100"
              >
                {total > 0
                  ? segments.map((s) =>
                      s.count > 0 ? (
                        <span
                          key={s.key}
                          className={s.className}
                          style={{ width: `${(s.count / total) * 100}%` }}
                        />
                      ) : null,
                    )
                  : null}
              </div>
              <ul className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                {segments.map((s) => (
                  <li key={s.key} className="flex items-center gap-2 text-ui">
                    <span aria-hidden className={cn("size-2.5 shrink-0 rounded-full", s.className)} />
                    <span className="min-w-0 flex-1 truncate text-muted-foreground">{s.label}</span>
                    <span className="num font-semibold text-foreground">{s.count}</span>
                  </li>
                ))}
              </ul>
            </>
          );
        })()}
      </Card>

      {finance ? (
        <Card className="p-4">
          <Overline>{t("financialOverview")} ({finance.currency})</Overline>
          <div className="mt-2 grid grid-cols-2 gap-4 md:grid-cols-4">
            <StatTile label={t("budget")} value={finance.budget ?? "—"} />
            <StatTile label={t("committed")} value={finance.committed ?? "—"} />
            <StatTile label={t("accrued")} value={finance.accrued ?? "—"} />
            <StatTile label={t("invoiced")} value={finance.invoiced ?? "—"} />
            <StatTile label={t("paid")} value={finance.paid ?? "—"} />
            <StatTile label={t("collected")} value={finance.collected ?? "—"} />
            <StatTile label={t("outstandingReceivables")} value={finance.outstandingReceivables ?? "—"} />
            <StatTile label={t("retention")} value={finance.retentionHeld ?? "—"} />
            <StatTile label={t("remainingBudget")} value={finance.remainingBudget ?? "—"} />
          </div>
        </Card>
      ) : null}

      {finance && Object.keys(finance.contractValueByCurrency ?? {}).length > 0 ? (
        <Card className="p-4">
          <Overline>{t("contractValue")}</Overline>
          <div className="mt-2 grid grid-cols-2 gap-4 md:grid-cols-4">
            {Object.entries(finance.contractValueByCurrency).map(([currency, value]) => (
              <StatTile key={currency} label={currency} value={value} />
            ))}
          </div>
        </Card>
      ) : null}

      <Card className="p-4">
        <Overline>{t("workQueue")}</Overline>
        <div className="mt-2 grid grid-cols-2 gap-4 md:grid-cols-4">
          <Link href="/procurement/purchase-requests" className="block">
            <StatTile label={t("pendingPurchaseRequests")} value={queue.pendingPurchaseRequests} />
          </Link>
          <Link href="/procurement/purchase-orders" className="block">
            <StatTile label={t("pendingPurchaseOrders")} value={queue.pendingPurchaseOrders} />
          </Link>
          <Link href="/procurement/goods-receipts" className="block">
            <StatTile label={t("pendingGoodsReceipts")} value={queue.pendingGoodsReceipts} />
          </Link>
          <Link href="/procurement/goods-receipts" className="block">
            <StatTile label={t("overdueDeliveries")} value={queue.overdueDeliveries} tone="warn" />
          </Link>
          <Link href="/procurement/supplier-invoices" className="block">
            <StatTile label={t("supplierInvoiceExceptions")} value={queue.supplierInvoiceExceptions} />
          </Link>
          <Link href="/procurement/payment-batches" className="block">
            <StatTile label={t("pendingCertificates")} value={queue.pendingCertificates} />
          </Link>
          <Link href="/procurement/payment-batches" className="block">
            <StatTile label={t("pendingPaymentBatches")} value={queue.pendingPaymentBatches} />
          </Link>
        </div>
        <div className="mt-3">
          <Link href="/cash/forecast" className="text-caption font-medium text-primary hover:underline">
            {t("cashForecastLink")}
          </Link>
        </div>
      </Card>

      <Card className="p-4">
        <Overline>{t("projects")}</Overline>
        {projects.items.length === 0 ? (
          <EmptyState title={t("noProjectsTitle")} description={t("noProjectsBody")} />
        ) : (
        <>
        <div className="mt-2 overflow-x-auto">
          <table className="w-full text-sm">
            <thead>
              <tr className="text-start">
                <th className="p-2">{t("projectCode")}</th>
                <th className="p-2">{t("projectName")}</th>
                <th className="p-2">{t("client")}</th>
                <th className="p-2">{t("projectManager")}</th>
                <th className="p-2">{t("status")}</th>
                <th className="p-2">{t("health")}</th>
                <th className="p-2">{t("financeSummary")}</th>
                <th className="p-2">{t("openExceptions")}</th>
                <th className="p-2">{t("openApprovals")}</th>
                <th className="p-2">{t("actualPct")}</th>
                <th className="p-2">{t("plannedPct")}</th>
              </tr>
            </thead>
            <tbody>
              {projects.items.map((p) => (
                <tr key={p.projectId} className="border-t">
                  <td className="p-2">
                    <Link href={`/projects/${p.projectId}`} className="text-primary hover:underline">
                      {p.code}
                    </Link>
                  </td>
                  <td className="p-2">
                    <Link href={`/projects/${p.projectId}`} className="hover:underline">
                      {p.nameEn ?? p.nameAr}
                    </Link>
                  </td>
                  <td className="p-2">{p.clientNameEn ?? p.clientNameAr ?? "—"}</td>
                  <td className="p-2">{p.projectManagerNameEn ?? p.projectManagerNameAr ?? "—"}</td>
                  <td className="p-2">{p.status}</td>
                  <td className="p-2">{p.health}</td>
                  <td className="p-2 text-xs">
                    {p.contractValue ?? "—"} / {p.finance?.approvedBudget ?? "—"} / {p.finance?.committedCost ?? "—"} ({p.finance?.financialUtilization ?? "—"})
                  </td>
                  <td className="p-2">{p.openExceptions}</td>
                  <td className="p-2">{p.openApprovals}</td>
                  <td className="p-2">{p.actualPct ?? "—"}</td>
                  <td className="p-2">{p.plannedPct ?? "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className="mt-3 flex items-center gap-3">
          <Button
            variant="outline"
            disabled={page <= 1}
            onClick={() => setPage((p) => Math.max(1, p - 1))}
          >
            {t("previous")}
          </Button>
          <span>
            {t("pageInfo", { page: projects.page, pageSize: projects.pageSize, total: projects.totalCount })}
          </span>
          <Button
            variant="outline"
            disabled={Number(page) * Number(projects.pageSize) >= Number(projects.totalCount)}
            onClick={() => setPage((p) => p + 1)}
          >
            {t("next")}
          </Button>
        </div>
        </>
        )}
      </Card>

      <Card className="p-4">
        <Overline>{t("recentActivity")}</Overline>
        <ul className="mt-2 flex flex-col gap-2">
          {data.recentActivity.map((a) => (
            <li key={a.id} className="text-sm">
              {a.at} — {a.moduleCode} {a.action} ({a.projectCode ?? "—"})
            </li>
          ))}
          {data.recentActivity.length === 0 ? <li className="text-muted-foreground">{t("noActivity")}</li> : null}
        </ul>
      </Card>

      <Card className="p-4">
        <Overline>{t("unavailable.title")}</Overline>
        <p className="mt-1 text-caption text-muted-foreground">{t("unavailable.body")}</p>
        <ul className="mt-2 grid gap-2 text-ui sm:grid-cols-2 lg:grid-cols-3">
          {[
            t("unavailable.companyIdentity"),
            t("unavailable.cashForecast"),
            t("unavailable.overdueActions"),
          ].map((label) => (
            <li key={label} className="flex items-center justify-between gap-3 rounded-md border border-border bg-sand-50 px-3 py-2">
              <span>{label}</span>
              <span className="text-caption text-muted-foreground">—</span>
            </li>
          ))}
        </ul>
      </Card>

      <div className="text-xs text-muted-foreground">
        {t("generatedAt", { value: data.generatedAt })}
      </div>
    </div>
  );
}