"use client";

import { useMemo } from "react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { Link } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PlanDto } from "./api";
import { OPERATOR_PERMISSIONS, canOperate } from "./permissions";
import { useCatalog, useOperatorSession, usePlans } from "./queries";
import { OperatorRetryButton } from "./retry-button";

export function PlansConsole() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId ?? "";
  const canManage = canOperate(session, OPERATOR_PERMISSIONS.catalogManage);

  const { data: plans = [], isLoading, isError, error, refetch } = usePlans(operatorId);
  const { data: catalog } = useCatalog(operatorId);

  const orderedPlans = useMemo(
    () => [...plans].sort((left, right) => left.tierRank - right.tierRank || left.code.localeCompare(right.code)),
    [plans],
  );

  const moduleNames = useMemo(() => {
    const map = new Map<string, string>();
    for (const mod of catalog?.modules ?? []) {
      map.set(mod.code, locale === "ar" ? mod.nameAr : mod.nameEn);
    }
    return map;
  }, [catalog, locale]);

  const columns: DataTableColumn<PlanDto>[] = [
    {
      key: "name",
      header: t("colPlan"),
      render: (plan) => (
        <div>
          <div className="font-semibold text-foreground">
            {locale === "ar" ? plan.nameAr : plan.nameEn}
          </div>
          <div className="num font-mono text-caption text-muted-foreground">{plan.code}</div>
        </div>
      ),
    },
    {
      key: "tier",
      header: t("tierRankLabel"),
      align: "end",
      render: (plan) => <span className="num font-mono">{plan.tierRank}</span>,
    },
    {
      key: "availability",
      header: t("colAvailability"),
      render: (plan) =>
        plan.isAvailableForNewSubscriptions ? (
          <StatusChip tone="ok">{t("availableYes")}</StatusChip>
        ) : (
          <StatusChip tone="neutral">{t("availableNo")}</StatusChip>
        ),
    },
    {
      key: "modules",
      header: t("colModulesIncluded"),
      render: (plan) => {
        const included = plan.modules.filter((mod) => mod.included);
        return (
          <div className="flex flex-wrap gap-1">
            {included.length > 0 ? (
              included.map((mod) => (
                <StatusChip key={mod.moduleCode} tone="neutral">
                  {moduleNames.get(mod.moduleCode) ?? mod.moduleCode}
                </StatusChip>
              ))
            ) : (
              <span className="text-caption text-muted-foreground">{t("noModulesIncluded")}</span>
            )}
          </div>
        );
      },
    },
    {
      key: "actions",
      header: t("colActions"),
      render: (plan) =>
        canManage ? (
          <Link
            href={`/operator/plans/${plan.code}`}
            className={buttonVariants({ variant: "outline", size: "sm" })}
          >
            {t("editPlan")}
          </Link>
        ) : null,
    },
  ];

  const matrixModules = useMemo(() => {
    const codes = new Set<string>();
    for (const plan of orderedPlans) {
      for (const mod of plan.modules) codes.add(mod.moduleCode);
    }
    return Array.from(codes).sort();
  }, [orderedPlans]);

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navPlans")}
        </div>
        <PageHeader
          title={t("plansTitle")}
          subtitle={t("plansSubtitle")}
          action={
            canManage ? (
              <Link href="/operator/plans/new" className={buttonVariants()}>
                {t("newPlan")}
              </Link>
            ) : null
          }
        />
      </div>

      {isError ? (
        <InfoBanner
          tone="danger"
          title={t("loadErrorTitle")}
          action={<OperatorRetryButton error={error} onRetry={() => refetch()} />}
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : (
        <DataTable
          columns={columns}
          rows={orderedPlans}
          getRowKey={(plan) => plan.code}
          loading={isLoading}
          caption={t("plansTitle")}
          emptyState={
            <EmptyState
              title={t("emptyPlans")}
              description={t("newPlanSubtitle")}
              action={
                canManage ? (
                  <Link href="/operator/plans/new" className={buttonVariants()}>
                    {t("newPlan")}
                  </Link>
                ) : null
              }
            />
          }
        />
      )}

      {orderedPlans.length > 0 && matrixModules.length > 0 ? (
        <Card className="space-y-3 overflow-x-auto p-5">
          <h2 className="text-h2 font-semibold text-foreground">{t("comparisonTitle")}</h2>
          <table className="w-full border-collapse text-start text-ui">
            <caption className="sr-only">{t("comparisonTitle")}</caption>
            <thead className="border-b-2 border-ink-900">
              <tr>
                <th scope="col" className="px-3 py-2 text-start text-overline text-ink-600">
                  {t("colModule")}
                </th>
                {orderedPlans.map((plan) => (
                  <th
                    key={plan.code}
                    scope="col"
                    className="px-3 py-2 text-center text-overline text-ink-600"
                  >
                    {locale === "ar" ? plan.nameAr : plan.nameEn}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {matrixModules.map((moduleCode) => (
                <tr key={moduleCode}>
                  <th scope="row" className="px-3 py-2 text-start font-medium">
                    {moduleNames.get(moduleCode) ?? moduleCode}
                    <span className="num ms-2 font-mono text-caption text-muted-foreground">
                      {moduleCode}
                    </span>
                  </th>
                  {orderedPlans.map((plan) => {
                    const entry = plan.modules.find(
                      (mod) => mod.moduleCode === moduleCode,
                    );
                    return (
                      <td key={plan.code} className="px-3 py-2 text-center">
                        {entry?.included ? (
                          <div className="space-y-1">
                            <StatusChip tone="ok">{t("includedLabel")}</StatusChip>

                          </div>
                        ) : (
                          <span className="text-muted-foreground">—</span>
                        )}
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      ) : null}
    </div>
  );
}
