"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, Inbox, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useMeasurementSheets, useCreateMeasurementSheet, useContract } from "../queries";

export function MeasurementSheetsManager({ contractId }: { contractId: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const contractQuery = useContract(contractId);
  const query = useMeasurementSheets(contractId);
  const createMutation = useCreateMeasurementSheet();
  const [periodEnd, setPeriodEnd] = useState("");

  const items = useMemo(() => query.data ?? [], [query.data]);

  return (
    <>
      <PageHeader title={t("measurementSheetsTitle")} subtitle={contractQuery.data ? `${contractQuery.data.contractNumber} · ${contractQuery.data.projectId}` : t("measurementSheetsSubtitle")} breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title"), href: "/contracts" }, { label: t("measurementSheetsTitle") }]} />
      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="period-end">{t("periodEnd")}</label>
            <input id="period-end" type="date" value={periodEnd} onChange={(e) => setPeriodEnd(e.target.value)} className="h-9 rounded border px-2" />
          </div>
          {can(PERMISSIONS.CONTRACTS_MEASUREMENT_EDIT) ? (
            <Button
            disabled={!periodEnd || createMutation.isPending}
            onClick={() => createMutation.mutate({ contractId, periodEnd }, { onSuccess: (created) => router.push(`/contracts/${contractId}/measurements/${created.id}`) })}
          >
            <Plus className="h-4 w-4" />
            {t("createMeasurementSheet")}
          </Button>
          ) : null}
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">{[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}</div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
          </Card>
        ) : items.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("noMeasurementSheets")} description={t("noMeasurementSheetsBody")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[700px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("sheetNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("period")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((item) => (
                    <tr key={item.id} className="cursor-pointer border-b border-border last:border-0 hover:bg-hover" onClick={() => router.push(`/contracts/${contractId}/measurements/${item.id}`)}>
                      <td className="px-4 py-3 font-medium text-foreground">{item.sheetNumber}</td>
                      <td className="px-4 py-3 text-muted-foreground">{formatDateValue(item.periodStart, { locale, numerals, dateStyle: "short" })} - {formatDateValue(item.periodEnd, { locale, numerals, dateStyle: "short" })}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.status}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}