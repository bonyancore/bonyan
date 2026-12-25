"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Layers } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { CostNav } from "@/features/budgets/components/cost-nav";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { CostFinancialSource } from "../api";
import { useCostFinancials } from "../queries";

export function sourceHref(sourceType: string, sourceId: string): string | null {
  switch (sourceType) {
    case "purchase_order":
      return `/procurement/purchase-orders/${sourceId}`;
    case "goods_receipt":
      return `/procurement/goods-receipts/${sourceId}`;
    case "supplier_invoice":
      return `/procurement/supplier-invoices/${sourceId}`;
    case "payment":
      return `/procurement/payment-batches/${sourceId}`;
    case "return_note":
      return `/procurement/return-notes/${sourceId}`;
    default:
      return null;
  }
}

export function CostFinancialsView() {
  const t = useTranslations("costFinancials");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_LEDGER_VIEW);

  const [groupBy, setGroupBy] = useState<"work_package" | "cost_code">("work_package");
  const [asOf, setAsOf] = useState("");
  const [expanded, setExpanded] = useState<Set<string>>(new Set());

  const query = useCostFinancials(activeProjectId ?? undefined, groupBy, asOf || undefined);
  const wpQuery = useProjectWorkPackages(activeProjectId ?? undefined);
  const ccQuery = useCostCodeTree();

  const nameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const wp of wpQuery.data?.data?.items ?? []) {
      map.set(wp.id, wp.code ?? wp.nameEn ?? wp.nameAr ?? wp.id);
    }
    for (const code of ccQuery.data?.data ?? []) {
      map.set(code.id, code.code ?? code.nameEn ?? code.nameAr ?? code.id);
    }
    return map;
  }, [wpQuery.data, ccQuery.data]);

  const currency = query.data?.currency ?? activeProject?.contractCurrency ?? "";

  if (!canView) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState icon={<Layers className="h-6 w-6" />} title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  const toggle = (id: string) =>
    setExpanded((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, currency, { locale, numerals }) : "—";
  const ratio = (value: number | null | undefined) =>
    value != null ? formatNumber(value, { locale, numerals }) : "—";

  const sourceLabel = (s: CostFinancialSource) => `${s.sourceType} · ${s.measure}`;

  return (
    <>
      <CostNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        <InfoBanner tone="info">{t("traceabilityNote")}</InfoBanner>

        <div className="flex flex-wrap items-end gap-3">
          <div className="flex gap-2">
            <Button
              size="sm"
              variant={groupBy === "work_package" ? "primary" : "outline"}
              onClick={() => setGroupBy("work_package")}
            >
              {t("byWorkPackage")}
            </Button>
            <Button
              size="sm"
              variant={groupBy === "cost_code" ? "primary" : "outline"}
              onClick={() => setGroupBy("cost_code")}
            >
              {t("byCostCode")}
            </Button>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="financials-as-of">
              {t("asOf")}
            </label>
            <Input
              id="financials-as-of"
              type="date"
              className="h-9 w-40"
              value={asOf}
              onChange={(e) => setAsOf(e.target.value)}
            />
          </div>
          {query.data ? (
            <div className="ms-auto text-caption text-muted-foreground">
              {t("asOf")}: {formatDateValue(query.data.asOf, { locale, numerals })} · {currency}
            </div>
          ) : null}
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status">
            {[0, 1, 2].map((i) => <Card key={i} className="h-16 animate-pulse" />)}
          </div>
        ) : query.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : (query.data?.rows ?? []).length === 0 ? (
          <EmptyState title={t("noRows")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1500px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("item")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("budget")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("committed")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("accrued")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("invoiced")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("paid")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("openCommitment")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("accruedNotPaid")}</th>
                    {groupBy === "work_package" ? (
                      <>
                        <th className="px-3 py-2 text-start font-medium">{t("pv")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("ev")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("eac")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("costVariance")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("forecastVariance")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("cpi")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("spi")}</th>
                      </>
                    ) : null}
                    <th className="px-3 py-2 text-start font-medium">{t("sources")}</th>
                  </tr>
                </thead>
                <tbody>
                  {(query.data?.rows ?? []).map((row) => {
                    const isExpanded = expanded.has(row.id);
                    const drillQuery =
                      groupBy === "cost_code"
                        ? `costCodeId=${row.id}`
                        : `workPackageId=${row.id}`;
                    return (
                      <tr key={row.id} className="border-b border-border align-top last:border-0">
                        <td className="px-3 py-2">
                          <button
                            type="button"
                            className="inline-flex items-center gap-1 text-start font-medium text-primary hover:underline"
                            onClick={() => toggle(row.id)}
                            aria-expanded={isExpanded}
                          >
                            <span>{isExpanded ? "▾" : "▸"}</span>
                            <span>{nameById.get(row.id) ?? row.id.slice(0, 8)}</span>
                          </button>
                        </td>
                        <td className="num px-3 py-2">{money(row.budget)}</td>
                        <td className="num px-3 py-2">{money(row.committed)}</td>
                        <td className="num px-3 py-2">{money(row.accrued)}</td>
                        <td className="num px-3 py-2">{money(row.invoiced)}</td>
                        <td className="num px-3 py-2">{money(row.paid)}</td>
                        <td className="num px-3 py-2">{money(row.openCommitment)}</td>
                        <td className="num px-3 py-2">{money(row.accruedNotPaid)}</td>
                        {groupBy === "work_package" ? (
                          <>
                            <td className="num px-3 py-2">{money(row.pv)}</td>
                            <td className="num px-3 py-2">{money(row.ev)}</td>
                            <td className="num px-3 py-2">{money(row.eac)}</td>
                            <td className="num px-3 py-2">{money(row.costVariance)}</td>
                            <td className="num px-3 py-2">{money(row.forecastVariance)}</td>
                            <td className="num px-3 py-2">{ratio(row.cpi)}</td>
                            <td className="num px-3 py-2">{ratio(row.spi)}</td>
                          </>
                        ) : null}
                        <td className="px-3 py-2 text-caption text-muted-foreground">
                          {row.sources.length > 0
                            ? t("sourceCount", { count: row.sources.length })
                            : t("noSources")}
                        </td>
                        {isExpanded ? (
                          <td colSpan={groupBy === "work_package" ? 16 : 9} className="bg-muted/30 px-4 py-3">
                            <div className="mb-2 flex flex-wrap items-center gap-3 text-caption">
                              <span className="font-medium text-foreground">{t("sources")}</span>
                              <Link
                                href={`/cost/ledger?${drillQuery}`}
                                className="font-medium text-primary hover:underline"
                              >
                                {t("openLedger")}
                              </Link>
                              <Link href="/cash/forecast" className="font-medium text-primary hover:underline">
                                {t("openCashForecast")}
                              </Link>
                            </div>
                            {row.sources.length === 0 ? (
                              <div className="text-caption text-muted-foreground">{t("noSourcesBody")}</div>
                            ) : (
                              <ul className="space-y-1 text-caption">
                                {row.sources.map((src) => {
                                  const href = sourceHref(src.sourceType, src.sourceId);
                                  return (
                                    <li key={`${src.sourceType}-${src.sourceId}-${src.measure}`} className="flex flex-wrap justify-between gap-2">
                                      <span>
                                        {href ? (
                                          <Link href={href} className="font-medium text-primary hover:underline">
                                            {sourceLabel(src)}
                                          </Link>
                                        ) : (
                                          <span>{sourceLabel(src)}</span>
                                        )}
                                        {" · "}
                                        <span className="text-muted-foreground">{src.sourceId}</span>
                                      </span>
                                      <span className="num">
                                        {money(src.amountBase)} · {t("entriesCount", { count: src.entryCount })} ·{" "}
                                        {formatDateValue(src.latestPostingDate, { locale, numerals, dateStyle: "short" })}
                                      </span>
                                    </li>
                                  );
                                })}
                              </ul>
                            )}
                          </td>
                        ) : null}
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
