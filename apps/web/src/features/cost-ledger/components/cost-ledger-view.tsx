"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Layers } from "lucide-react";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useCan } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { useCostLedgerList, useCostLedgerSummary, useCostLedgerUnallocated } from "../queries";

type Tab = "summary" | "entries" | "unallocated";

export function CostLedgerView() {
  const t = useTranslations("costLedger");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_LEDGER_VIEW);

  const [tab, setTab] = useState<Tab>("summary");
  const [measureFilter, setMeasureFilter] = useState<string>("");

  const summaryQuery = useCostLedgerSummary(activeProjectId ?? undefined);
  const unallocatedQuery = useCostLedgerUnallocated(activeProjectId ?? undefined);
  const listQuery = useCostLedgerList({
    projectId: activeProjectId ?? undefined,
    measure: measureFilter || undefined,
    limit: 50,
  });

  const currency = summaryQuery.data?.currency ?? activeProject?.contractCurrency ?? "";

  const entries = listQuery.data?.items ?? [];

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
          icon={<Layers className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="flex gap-2 border-b border-border">
        {(["summary", "entries", "unallocated"] as Tab[]).map((value) => (
          <button
            key={value}
            type="button"
            onClick={() => setTab(value)}
            className={`px-3 py-2 text-ui ${tab === value ? "border-b-2 border-primary text-foreground" : "text-muted-foreground"}`}
          >
            {t(value)}
          </button>
        ))}
      </div>

      {tab === "summary" ? (
        <Card className="space-y-4 p-5">
          {summaryQuery.isLoading ? (
            <div className="space-y-2" role="status">
              <Card className="h-16 animate-pulse" />
              <Card className="h-16 animate-pulse" />
            </div>
          ) : summaryQuery.isError ? (
            <InfoBanner tone="danger">{tErrors(resolveErrorKey(summaryQuery.error))}</InfoBanner>
          ) : summaryQuery.data ? (
            <>
              <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                {summaryQuery.data.byMeasure.map((row) => (
                  <Card key={row.measure} className="p-4">
                    <Overline>{t(row.measure.toLowerCase() as never)}</Overline>
                    <p className="num text-h2 font-semibold text-foreground">
                      {formatCurrency(row.amountBase, currency, { locale, numerals })}
                    </p>
                    <p className="text-caption text-muted-foreground">
                      {row.entryCount} {t("entriesCount")}
                    </p>
                  </Card>
                ))}
              </div>
              <div className="grid grid-cols-2 gap-3">
                <Card className="p-4">
                  <Overline>{t("openCommitment")}</Overline>
                  <p className="num text-h2 font-semibold text-foreground">
                    {formatCurrency(summaryQuery.data.openCommitment, currency, { locale, numerals })}
                  </p>
                </Card>
                <Card className="p-4">
                  <Overline>{t("accruedNotPaid")}</Overline>
                  <p className="num text-h2 font-semibold text-foreground">
                    {formatCurrency(summaryQuery.data.accruedNotPaid, currency, { locale, numerals })}
                  </p>
                </Card>
              </div>
              {summaryQuery.data.byCategory.length > 0 ? (
                <div className="overflow-x-auto">
                  <table className="w-full border-collapse text-ui">
                    <thead>
                      <tr className="border-b border-border text-start text-caption text-muted-foreground">
                        <th className="px-3 py-2 text-start font-medium">{t("category")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("measure")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("amountBase")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("entriesCount")}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {summaryQuery.data.byCategory.map((row, idx) => (
                        <tr key={idx} className="border-b border-border last:border-0">
                          <td className="px-3 py-2">{row.category ?? "—"}</td>
                          <td className="px-3 py-2">{row.measure}</td>
                          <td className="num px-3 py-2">
                            {formatCurrency(row.amountBase, currency, { locale, numerals })}
                          </td>
                          <td className="num px-3 py-2">{row.entryCount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : null}
            </>
          ) : (
            <EmptyState title={t("noEntries")} />
          )}
        </Card>
      ) : null}

      {tab === "entries" ? (
        <Card className="space-y-4 p-5">
          <div className="flex items-end gap-2">
            <label className="text-caption text-muted-foreground" htmlFor="measure-filter">
              {t("measure")}
            </label>
            <select
              id="measure-filter"
              className="h-9 rounded-md border border-border bg-background px-2 text-ui"
              value={measureFilter}
              onChange={(e) => setMeasureFilter(e.target.value)}
            >
              <option value="">{t("allMeasures")}</option>
              {["committed", "accrued", "invoiced", "paid"].map((m) => (
                <option key={m} value={m.toUpperCase()}>
                  {t(m as never)}
                </option>
              ))}
            </select>
          </div>

          {listQuery.isLoading && entries.length === 0 ? (
            <div className="space-y-2" role="status">
              {[0, 1, 2].map((i) => (
                <Card key={i} className="h-16 animate-pulse" />
              ))}
            </div>
          ) : listQuery.isError ? (
            <InfoBanner tone="danger">{tErrors(resolveErrorKey(listQuery.error))}</InfoBanner>
          ) : entries.length === 0 ? (
            <EmptyState title={t("noEntries")} />
          ) : (
            <>
              <div className="overflow-x-auto">
                <table className="w-full border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th className="px-3 py-2 text-start font-medium">{t("postingDate")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("measure")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("costCategory")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("sourceType")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("amountBase")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {entries.map((e) => (
                      <tr key={e.id} className="border-b border-border last:border-0">
                        <td className="px-3 py-2 text-muted-foreground">
                          {formatDateValue(e.postingDate, { locale, numerals })}
                        </td>
                        <td className="px-3 py-2">{e.measure}</td>
                        <td className="px-3 py-2">{e.costCategory ?? "—"}</td>
                        <td className="px-3 py-2 text-muted-foreground">{e.sourceType}</td>
                        <td className="num px-3 py-2">
                          {formatCurrency(e.amountBase, currency, { locale, numerals })}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </Card>
      ) : null}

      {tab === "unallocated" ? (
        <Card className="space-y-4 p-5">
          {unallocatedQuery.isLoading ? (
            <div className="space-y-2" role="status">
              {[0, 1, 2].map((i) => (
                <Card key={i} className="h-16 animate-pulse" />
              ))}
            </div>
          ) : unallocatedQuery.isError ? (
            <InfoBanner tone="danger">{tErrors(resolveErrorKey(unallocatedQuery.error))}</InfoBanner>
          ) : (unallocatedQuery.data?.rows ?? []).length === 0 ? (
            <EmptyState title={t("noUnallocated")} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("costCategory")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("measure")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("amountBase")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("entriesCount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {(unallocatedQuery.data?.rows ?? []).map((row, idx) => (
                    <tr key={idx} className="border-b border-border last:border-0">
                      <td className="px-3 py-2">{row.costCategory ?? "—"}</td>
                      <td className="px-3 py-2">{row.measure}</td>
                      <td className="num px-3 py-2">
                        {formatCurrency(row.amountBase, currency, { locale, numerals })}
                      </td>
                      <td className="num px-3 py-2">{row.entryCount}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      ) : null}
    </>
  );
}