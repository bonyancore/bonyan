"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useCan } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { useMarkPayablePaid, usePayables } from "../queries";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";

export function PayablesView() {
  const t = useTranslations("cashPayables");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.CASH_PAYABLE_VIEW);
  const markMutation = useMarkPayablePaid();
  const [paidFilter, setPaidFilter] = useState<string>("");

  const paidOnly = paidFilter === "paid" ? true : paidFilter === "open" ? false : undefined;
  const query = usePayables({ projectId: activeProjectId ?? undefined, paidOnly, pageSize: 50 });
  const currency = activeProject?.contractCurrency ?? "";

  const handleMark = (p: { id: string; amountBase: number }) => {
    const today = new Date().toISOString().slice(0, 10);
    markMutation.mutate({ id: p.id, paidDate: today, paidAmountBase: p.amountBase });
  };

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

  const rows = query.data ?? [];

  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <div className="flex items-end gap-2">
        <label className="text-caption text-muted-foreground" htmlFor="pay-filter">
          {t("status")}
        </label>
        <select
          id="pay-filter"
          className="h-9 rounded-md border border-border bg-background px-2 text-ui"
          value={paidFilter}
          onChange={(e) => setPaidFilter(e.target.value)}
        >
          <option value="">{t("all")}</option>
          <option value="open">{t("open")}</option>
          <option value="paid">{t("paid")}</option>
        </select>
      </div>

      {query.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : query.isError ? (
        <InfoBanner tone="danger">{tErrors(resolveErrorKey(query.error))}</InfoBanner>
      ) : rows.length === 0 ? (
        <EmptyState title={t("noRows")} />
      ) : (
        <Card className="overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="px-3 py-2 text-start font-medium">{t("dueDate")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("source")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("amount")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("priority")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("actions")}</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((p) => (
                  <tr key={p.id} className="border-b border-border last:border-0">
                    <td className="px-3 py-2 text-muted-foreground">
                      {formatDateValue(p.dueDate, { locale, numerals })}
                    </td>
                    <td className="px-3 py-2">{p.sourceType}</td>
                    <td className="num px-3 py-2">
                      {formatCurrency(p.amountBase, p.currency || currency, { locale, numerals })}
                    </td>
                    <td className="px-3 py-2">{p.priority}</td>
                    <td className="px-3 py-2">{p.paid ? t("paid") : t("open")}</td>
                    <td className="px-3 py-2">
                      {!p.paid ? (
                        <Button
                          size="sm"
                          variant="outline"
                          onClick={() => handleMark(p)}
                          disabled={markMutation.isPending}
                        >
                          {t("markPaid")}
                        </Button>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}
    </>
  );
}