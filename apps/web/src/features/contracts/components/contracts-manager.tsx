"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, Inbox } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PERMISSIONS } from "@/features/authorization";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { ContractSummary } from "../api";
import { useContracts } from "../queries";

const STATUSES = ["draft", "signed", "active", "suspended", "completed", "terminated", "closed"] as const;

export function ContractsManager() {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const router = useRouter();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();

  const [statusFilter, setStatusFilter] = useState<string>("");
  const query = useContracts(activeProjectId ?? undefined, statusFilter || undefined);
  const items = useMemo(() => query.data ?? [], [query.data]);

  if (!activeProjectId) {
    return (
      <>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
          actions={can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW) ? (
            <Button size="sm" variant="outline" onClick={() => router.push("/contracts/payment-applications")}>{t("openPaymentApplications")}</Button>
          ) : null}
        />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
        actions={can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW) ? (
          <Button size="sm" variant="outline" onClick={() => router.push("/contracts/payment-applications")}>{t("openPaymentApplications")}</Button>
        ) : null}
      />
      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="contract-status">{t("status")}</label>
            <select id="contract-status" className="h-9 rounded border px-2" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
              <option value="">{t("allStatuses")}</option>
              {STATUSES.map((status) => <option key={status} value={status}>{status}</option>)}
            </select>
          </div>
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">{[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}</div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
            <Button variant="outline" size="sm" onClick={() => query.refetch()}>{t("retry")}</Button>
          </Card>
        ) : items.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("emptyTitle")} description={t("emptyBody")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[900px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("titleField")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currency")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractValue")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedDate")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((item: ContractSummary) => (
                    <tr key={item.id} className="cursor-pointer border-b border-border last:border-0 hover:bg-hover" onClick={() => router.push(`/contracts/${item.id}`)} tabIndex={0} onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); router.push(`/contracts/${item.id}`); } }}>
                      <td className="px-4 py-3 font-medium text-foreground">{item.contractNumber}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.title}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.status}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currency}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currentContractValue !== null ? formatCurrency(item.currentContractValue, item.currency, { locale, numerals }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.signedDate ? formatDateValue(item.signedDate, { locale, numerals, dateStyle: "short" }) : "—"}</td>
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