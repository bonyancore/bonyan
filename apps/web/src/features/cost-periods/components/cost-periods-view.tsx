"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { CalendarDays } from "lucide-react";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useCan } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { useCostPeriod, useCostPeriods } from "../queries";
import { formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";

export function CostPeriodsView() {
  const t = useTranslations("costPeriods");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_PERIOD_VIEW);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [yearFilter, setYearFilter] = useState<string>("");

  const periodsQuery = useCostPeriods(
    activeProjectId ?? undefined,
    yearFilter ? Number(yearFilter) : undefined,
  );
  const detailQuery = useCostPeriod(selectedId ?? undefined);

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
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  const periods = periodsQuery.data ?? [];

  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <div className="flex items-end gap-2">
        <label className="text-caption text-muted-foreground" htmlFor="year-filter">
          {t("year")}
        </label>
        <input
          id="year-filter"
          type="number"
          className="h-9 w-24 rounded-md border border-border bg-background px-2 text-ui"
          value={yearFilter}
          onChange={(e) => setYearFilter(e.target.value)}
          placeholder={t("allYears")}
        />
      </div>

      {periodsQuery.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : periodsQuery.isError ? (
        <InfoBanner tone="danger">{tErrors(resolveErrorKey(periodsQuery.error))}</InfoBanner>
      ) : periods.length === 0 ? (
        <EmptyState title={t("noPeriods")} />
      ) : (
        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("year")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("month")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("snapshotVersion")}</th>
                  </tr>
                </thead>
                <tbody>
                  {periods.map((p) => (
                    <tr
                      key={p.id}
                      className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selectedId === p.id ? "bg-hover" : ""}`}
                      onClick={() => setSelectedId(p.id)}
                    >
                      <td className="px-3 py-2">{p.year}</td>
                      <td className="px-3 py-2">{p.month}</td>
                      <td className="px-3 py-2">{p.status}</td>
                      <td className="num px-3 py-2">{p.snapshotVersion}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>

          <Card className="space-y-3 p-5">
            {!selectedId ? (
              <EmptyState
                icon={<CalendarDays className="h-6 w-6" />}
                title={t("selectPeriod")}
              />
            ) : detailQuery.isLoading ? (
              <Card className="h-32 animate-pulse" />
            ) : detailQuery.isError ? (
              <InfoBanner tone="danger">{tErrors(resolveErrorKey(detailQuery.error))}</InfoBanner>
            ) : detailQuery.data ? (
              <>
                <Overline>{t("detail")}</Overline>
                <div className="grid grid-cols-2 gap-2 text-ui">
                  <span className="text-muted-foreground">{t("status")}</span>
                  <span>{detailQuery.data.status}</span>
                  <span className="text-muted-foreground">{t("preparedAt")}</span>
                  <span>
                    {detailQuery.data.preparedAt
                      ? formatDateValue(detailQuery.data.preparedAt, { locale, numerals })
                      : "—"}
                  </span>
                  <span className="text-muted-foreground">{t("closedAt")}</span>
                  <span>
                    {detailQuery.data.closedAt
                      ? formatDateValue(detailQuery.data.closedAt, { locale, numerals })
                      : "—"}
                  </span>
                  <span className="text-muted-foreground">{t("reopenReason")}</span>
                  <span>{detailQuery.data.reopenReason ?? "—"}</span>
                </div>
              </>
            ) : null}
          </Card>
        </div>
      )}
    </>
  );
}