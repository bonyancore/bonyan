"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter, useSearchParams } from "next/navigation";
import { AlertTriangle, Inbox, Plus, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PaymentApplicationSummary } from "../api";
import { usePaymentApplications } from "../queries";

const STATUSES = [
  "draft",
  "pending_review",
  "reviewed",
  "submitted",
  "returned",
  "certified",
  "invoiced",
  "partially_collected",
  "collected",
  "cancelled",
] as const;

const POST_SUBMIT_STATUSES = new Set([
  "submitted",
  "returned",
  "certified",
  "invoiced",
  "partially_collected",
  "collected",
]);

const CERTIFIED_STATUSES = new Set([
  "certified",
  "invoiced",
  "partially_collected",
  "collected",
]);

export function PaymentApplicationsManager() {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const searchParams = useSearchParams();
  const { activeProjectId } = useActiveProject();
  const [statusFilter, setStatusFilter] = useState<string>("");
  const [search, setSearch] = useState<string>("");
  const [page, setPage] = useState<number>(1);
  const pageSize = 25;

  const contractIdFilter = searchParams.get("contractId") ?? undefined;
  const query = usePaymentApplications({
    projectId: activeProjectId ?? undefined,
    contractId: contractIdFilter,
    status: statusFilter || undefined,
    search: search.trim() || undefined,
    page,
    pageSize,
  });
  const pageData = query.data as unknown as
    | PaymentApplicationSummary[]
    | { items?: PaymentApplicationSummary[]; totalCount?: number }
    | undefined;
  const items = useMemo(() => {
    if (Array.isArray(pageData)) return pageData;
    return pageData?.items ?? [];
  }, [pageData]);
  const totalCount = Array.isArray(pageData) ? pageData.length : (pageData?.totalCount ?? items.length);
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  const nextAction = (
    status: string,
  ): "nextActionRequestReview" | "nextActionReview" | "nextActionSubmit" | "nextActionRevise" | "nextActionCertify" | null => {
    switch (status) {
      case "draft":
        return can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_UPDATE) ? "nextActionRequestReview" : null;
      case "pending_review":
        return can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_REVIEW) ? "nextActionReview" : null;
      case "reviewed":
        return can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_SUBMIT) ? "nextActionSubmit" : null;
      case "returned":
        return can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_CREATE) ? "nextActionRevise" : null;
      case "submitted":
        return can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_RECORD_CERTIFICATION) ? "nextActionCertify" : null;
      default:
        return null;
    }
  };

  const openApplication = (id: string) => router.push(`/contracts/payment-applications/${id}`);

  return (
    <>
      <PageHeader
        title={t("paymentApplicationsTitle")}
        subtitle={t("paymentApplicationsSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: t("paymentApplicationsTitle") },
        ]}
      />
      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-application-status">
              {t("status")}
            </label>
            <select
              id="payment-application-status"
              className="h-9 rounded border px-2"
              value={statusFilter}
              onChange={(e) => {
                setPage(1);
                setStatusFilter(e.target.value);
              }}
            >
              <option value="">{t("allStatuses")}</option>
              {STATUSES.map((status) => (
                <option key={status} value={status}>{status}</option>
              )              )}
            </select>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-application-search">
              {t("search")}
            </label>
            <div className="relative">
              <Search className="absolute start-2 top-2.5 h-4 w-4 text-muted-foreground" />
              <input
                id="payment-application-search"
                type="search"
                className="h-9 rounded border ps-8 pe-2"
                value={search}
                placeholder={t("searchPaymentApplications")}
                onChange={(e) => {
                  setPage(1);
                  setSearch(e.target.value);
                }}
              />
            </div>
          </div>
          {contractIdFilter ? (
            <div className="flex items-center gap-2 text-caption text-muted-foreground">
              <span>{t("contract")}: {contractIdFilter}</span>
              <Button
                size="sm"
                variant="outline"
                onClick={() => router.push("/contracts/payment-applications")}
              >
                {t("clearContractFilter")}
              </Button>
            </div>
          ) : null}
          {can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_CREATE) ? (
            <Button
              size="sm"
              onClick={() =>
                router.push(
                  contractIdFilter
                    ? `/contracts/payment-applications/new?contractId=${encodeURIComponent(contractIdFilter)}`
                    : "/contracts/payment-applications/new",
                )
              }
            >
              <Plus className="h-4 w-4" />
              {t("newPaymentApplication")}
            </Button>
          ) : null}
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">
            {[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}
          </div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
            <Button variant="outline" size="sm" onClick={() => query.refetch()}>{t("retry")}</Button>
          </Card>
        ) : items.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={t("noPaymentApplications")}
            description={t("noPaymentApplicationsFilterBody")}
          />
        ) : (
          <Card className="overflow-hidden">
            <div className="border-b border-border px-4 py-2 text-caption text-muted-foreground">
              {t("paymentStatesDerivedNote")}
            </div>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1650px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("applicationNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contract")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("project")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("period")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("grossAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("deductionsTotal")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("netAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("payableAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("submittedState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("certifiedState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paidState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("expectedCertification")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("nextAction")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((item: PaymentApplicationSummary) => {
                    const actionKey = nextAction(item.status);
                    const isSubmitted = POST_SUBMIT_STATUSES.has(item.status);
                    const isCertified = CERTIFIED_STATUSES.has(item.status);
                    const collectionState = item.collectionState ?? item.status;
                    const paidKey: "statePaid" | "statePartiallyPaid" | "stateNotPaid" | null =
                      collectionState === "collected"
                        ? "statePaid"
                        : collectionState === "partially_collected"
                          ? "statePartiallyPaid"
                          : isSubmitted || isCertified
                            ? "stateNotPaid"
                            : null;
                    return (
                      <tr
                        key={item.id}
                        className="cursor-pointer border-b border-border last:border-0 hover:bg-hover"
                        onClick={() => openApplication(item.id)}
                        tabIndex={0}
                        onKeyDown={(e) => {
                          if (e.key === "Enter" || e.key === " ") {
                            e.preventDefault();
                            openApplication(item.id);
                          }
                        }}
                      >
                        <td className="px-4 py-3">
                          <div className="font-medium text-foreground">{item.applicationNumber}</div>
                          <div className="text-caption text-muted-foreground">{t("revision")} {item.revisionNo}</div>
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">{item.contractId}</td>
                        <td className="px-4 py-3 text-muted-foreground">{item.projectId}</td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {formatDateValue(item.periodStart, { locale, numerals, dateStyle: "short" })} - {formatDateValue(item.periodEnd, { locale, numerals, dateStyle: "short" })}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">{item.status}</td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.grossAmount != null ? formatCurrency(item.grossAmount, item.currency, { locale, numerals }) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.deductionsTotal != null ? formatCurrency(item.deductionsTotal, item.currency, { locale, numerals }) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.netAmount != null ? formatCurrency(item.netAmount, item.currency, { locale, numerals }) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.payableAmount != null ? formatCurrency(item.payableAmount, item.currency, { locale, numerals }) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.submittedAt
                            ? formatDateValue(item.submittedAt, { locale, numerals, dateStyle: "short" })
                            : isSubmitted
                              ? "—"
                              : t("stateNotSubmitted")}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.certificateNumber
                            ? `${item.certificateNumber}${item.certifiedDate ? ` · ${formatDateValue(item.certifiedDate, { locale, numerals, dateStyle: "short" })}` : ""}`
                            : isCertified
                              ? t("stateCertified")
                              : t("stateNotCertified")}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {paidKey ? t(paidKey) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {item.expectedCertificationDate ? formatDateValue(item.expectedCertificationDate, { locale, numerals, dateStyle: "short" }) : "—"}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">{actionKey ? t(actionKey) : "—"}</td>
                        <td className="px-4 py-3">
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={(e) => {
                              e.stopPropagation();
                              openApplication(item.id);
                            }}
                          >
                            {t("openApplication")}
                          </Button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
        )}
        {items.length > 0 ? (
          <div className="flex items-center justify-between gap-3 text-caption text-muted-foreground">
            <span>{t("pageOfTotal", { page, totalPages, total: totalCount })}</span>
            <div className="flex gap-2">
              <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage((p) => Math.max(1, p - 1))}>
                {t("previousPage")}
              </Button>
              <Button size="sm" variant="outline" disabled={page >= totalPages} onClick={() => setPage((p) => Math.min(totalPages, p + 1))}>
                {t("nextPage")}
              </Button>
            </div>
          </div>
        ) : null}
      </div>
    </>
  );
}
