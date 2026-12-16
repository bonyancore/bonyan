"use client";

import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Calculator } from "lucide-react";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useCan, useCanTenant } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { listCostCodes } from "@/features/cost-codes/api";
import { useBudget, useBudgets } from "../queries";
import { formatCurrency } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";

export function BudgetsView() {
  const t = useTranslations("budgets");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_BUDGET_VIEW);
  const canViewWorkPackages = useCan("core.work_package.view");
  const canViewCostCodes = useCanTenant("core.cost_code.view");
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const budgetsQuery = useBudgets(activeProjectId ?? undefined);
  const detailQuery = useBudget(selectedId ?? undefined);
  const workPackagesQuery = useProjectWorkPackages(activeProjectId ?? undefined, canViewWorkPackages);
  const costCodesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "cost-codes", "picker"],
    queryFn: ({ signal }) => listCostCodes(undefined, signal),
    enabled: Boolean(user?.tenantId && canViewCostCodes),
  });

  const workPackageLabels = useMemo(() => {
    const labels = new Map<string, string>();
    for (const wp of workPackagesQuery.data?.data?.items ?? []) {
      const name = locale === "ar" ? wp.nameAr : wp.nameEn || wp.nameAr;
      labels.set(wp.id, `${wp.code} — ${name}`);
    }
    return labels;
  }, [workPackagesQuery.data, locale]);

  const costCodeLabels = useMemo(() => {
    const labels = new Map<string, string>();
    for (const cc of costCodesQuery.data?.data ?? []) {
      const name = locale === "ar" ? cc.nameAr : cc.nameEn || cc.nameAr;
      labels.set(cc.id, `${cc.code} — ${name}`);
    }
    return labels;
  }, [costCodesQuery.data, locale]);

  if (!canView) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }
  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<Calculator className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const budgets = budgetsQuery.data ?? [];

  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      {budgetsQuery.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : budgetsQuery.isError ? (
        <InfoBanner tone="danger">{tErrors(resolveErrorKey(budgetsQuery.error))}</InfoBanner>
      ) : budgets.length === 0 ? (
        <EmptyState title={t("noBudgets")} />
      ) : (
        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("version")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("current")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("total")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("lineCount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {budgets.map((b) => (
                    <tr
                      key={b.id}
                      className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selectedId === b.id ? "bg-hover" : ""}`}
                      onClick={() => setSelectedId(b.id)}
                    >
                      <td className="px-3 py-2">
                        {b.number ?? `v${b.version}`}
                      </td>
                      <td className="px-3 py-2">{b.status}</td>
                      <td className="px-3 py-2">{b.isCurrent ? t("yes") : t("no")}</td>
                      <td className="num px-3 py-2">
                        {b.totalAmount === null || b.totalAmount === undefined
                          ? "—"
                          : formatCurrency(b.totalAmount, b.currency, { locale, numerals })}
                      </td>
                      <td className="num px-3 py-2">{b.lineCount}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>

          <Card className="space-y-3 p-5">
            {!selectedId ? (
              <EmptyState icon={<Calculator className="h-6 w-6" />} title={t("selectBudget")} />
            ) : detailQuery.isLoading ? (
              <Card className="h-32 animate-pulse" />
            ) : detailQuery.isError ? (
              <InfoBanner tone="danger">{tErrors(resolveErrorKey(detailQuery.error))}</InfoBanner>
            ) : detailQuery.data ? (
              <>
                <Overline>{t("detail")}</Overline>
                <div className="grid grid-cols-2 gap-2 text-ui">
                  <span className="text-muted-foreground">{t("version")}</span>
                  <span>
                    {detailQuery.data.number ?? `v${detailQuery.data.version}`}
                  </span>
                  <span className="text-muted-foreground">{t("status")}</span>
                  <span>{detailQuery.data.status}</span>
                  <span className="text-muted-foreground">{t("changeReason")}</span>
                  <span>{detailQuery.data.changeReason ?? "—"}</span>
                </div>
                <div className="overflow-x-auto">
                  <table className="w-full border-collapse text-ui">
                    <thead>
                      <tr className="border-b border-border text-start text-caption text-muted-foreground">
                        <th className="px-3 py-2 text-start font-medium">{t("workPackage")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("costCode")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("material")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("labour")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("subcontract")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("equipment")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("other")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("lineTotal")}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {detailQuery.data.lines.map((line) => (
                        <tr key={line.id} className="border-b border-border last:border-0">
                          <td className="px-3 py-2 text-caption">
                            {workPackageLabels.get(line.workPackageId) ??
                              (workPackagesQuery.isLoading ? "…" : line.workPackageId)}
                          </td>
                          <td className="px-3 py-2 text-caption">
                            {costCodeLabels.get(line.costCodeId) ??
                              (costCodesQuery.isLoading ? "…" : line.costCodeId)}
                          </td>
                          {[line.material, line.labour, line.subcontract, line.equipment, line.other, line.totalAmount].map(
                            (amount, idx) => (
                              <td key={idx} className="num px-3 py-2">
                                {amount === null || amount === undefined
                                  ? "—"
                                  : formatCurrency(amount, detailQuery.data.currency, { locale, numerals })}
                              </td>
                            ),
                          )}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            ) : null}
          </Card>
        </div>
      )}
    </>
  );
}
