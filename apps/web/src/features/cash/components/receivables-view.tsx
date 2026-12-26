"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import type { Receivable } from "../api";
import { useMarkReceivableReceived, useReceivableHistory, useReceivables } from "../queries";
import { CashNav } from "./cash-nav";
import { ReceivableActionsPanel } from "./receivable-actions-panel";
import { ReceivablesExtras } from "./receivables-extras";

function receivableSourceHref(r: Receivable): string | null {
  if (r.sourceType === "supplier_invoice") {
    return `/procurement/supplier-invoices/${r.sourceId}`;
  }
  if (r.sourceType === "supplier_return") {
    return `/procurement/return-notes/${r.sourceId}`;
  }
  if (r.sourceType === "payment_application" || r.sourceType === "payment_certificate") {
    return `/contracts/payment-applications/${r.sourceId}`;
  }
  if (r.sourceType === "retention_release" && r.sourceParentId) {
    return `/contracts/${r.sourceParentId}/retention`;
  }
  if (r.sourceType === "variation_order") {
    return `/contracts/variations/${r.sourceId}`;
  }
  return null;
}

export function ReceivablesView() {
  const t = useTranslations("cashReceivables");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.CASH_RECEIVABLE_VIEW);
  const canManage = useCan(PERMISSIONS.CASH_RECEIVABLE_MANAGE);
  const markMutation = useMarkReceivableReceived();

  const [receivedFilter, setReceivedFilter] = useState<string>("");
  const [fromDate, setFromDate] = useState<string>("");
  const [toDate, setToDate] = useState<string>("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [markTarget, setMarkTarget] = useState<Receivable | null>(null);
  const [markDate, setMarkDate] = useState<string>(() => new Date().toISOString().slice(0, 10));
  const [markAmount, setMarkAmount] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);

  const query = useReceivables({
    projectId: activeProjectId ?? undefined,
    receivedOnly: receivedFilter === "open" ? false : undefined,
    pageSize: 50,
  });
  const historyQuery = useReceivableHistory(selectedId ?? undefined);
  const currency = activeProject?.contractCurrency ?? "";
  const today = new Date().toISOString().slice(0, 10);

  const rows = useMemo(() => {
    return (query.data ?? []).filter((r) => {
      const overdue = !r.received && r.expectedDate < today;
      if (receivedFilter === "received" && !r.received) return false;
      if (receivedFilter === "open" && r.received) return false;
      if (receivedFilter === "overdue" && !overdue) return false;
      if (fromDate && r.expectedDate < fromDate) return false;
      if (toDate && r.expectedDate > toDate) return false;
      return true;
    });
  }, [query.data, receivedFilter, fromDate, toDate, today]);

  const summary = useMemo(() => {
    let expectedTotal = 0;
    let collectedTotal = 0;
    let outstandingTotal = 0;
    let overdueOutstanding = 0;
    let retentionOutstanding = 0;
    let retentionCount = 0;
    for (const r of rows) {
      const collected = r.receivedAmountBase ?? 0;
      const outstanding = Math.max(0, r.amountBase - collected);
      expectedTotal += r.amountBase;
      collectedTotal += collected;
      outstandingTotal += outstanding;
      if (!r.received && r.expectedDate < today) {
        overdueOutstanding += outstanding;
      }
      if (r.sourceType === "retention_release") {
        retentionCount += 1;
        retentionOutstanding += outstanding;
      }
    }
    return {
      expectedTotal,
      collectedTotal,
      outstandingTotal,
      overdueOutstanding,
      retentionOutstanding,
      retentionCount,
    };
  }, [rows, today]);

  const summaryCurrency = currency || rows[0]?.currency || "";
  const selected = rows.find((r) => r.id === selectedId) ?? null;

  const sourceLabel = (value: string) => {
    switch (value) {
      case "supplier_return":
        return t("sourceTypes.supplier_return");
      case "supplier_invoice":
        return t("sourceTypes.supplier_invoice");
      case "payment_application":
        return t("sourceTypes.payment_application");
      case "payment_certificate":
        return t("sourceTypes.payment_certificate");
      case "retention_release":
        return t("sourceTypes.retention_release");
      case "variation_order":
        return t("sourceTypes.variation_order");
      case "manual":
        return t("sourceTypes.manual");
      default:
        return value;
    }
  };

  if (!canView) {
    return (
      <>
        <CashNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }
  if (!activeProjectId) {
    return (
      <>
        <CashNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  const openMarkForm = (r: Receivable) => {
    const outstanding = Math.max(0, r.amountBase - (r.receivedAmountBase ?? 0));
    setMarkTarget(r);
    setMarkDate(today);
    setMarkAmount(String(outstanding));
    setActionError(null);
  };

  const markAmountNumber = Number(markAmount);
  const markAmountValid = markDate !== "" && Number.isFinite(markAmountNumber) && markAmountNumber > 0;

  return (
    <>
      <CashNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
        <InfoBanner tone="info">{t("expectedVsCollectedNote")}</InfoBanner>

        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
          <Card className="p-4">
            <Overline>{t("expectedTotal")}</Overline>
            <div className="num mt-1 text-ui font-medium">
              {formatCurrency(summary.expectedTotal, summaryCurrency, { locale, numerals })}
            </div>
          </Card>
          <Card className="p-4">
            <Overline>{t("collectedTotal")}</Overline>
            <div className="num mt-1 text-ui font-medium">
              {formatCurrency(summary.collectedTotal, summaryCurrency, { locale, numerals })}
            </div>
          </Card>
          <Card className="p-4">
            <Overline>{t("outstandingTotal")}</Overline>
            <div className="num mt-1 text-ui font-medium">
              {formatCurrency(summary.outstandingTotal, summaryCurrency, { locale, numerals })}
            </div>
          </Card>
          <Card className="p-4">
            <Overline>{t("overdueOutstanding")}</Overline>
            <div className="num mt-1 text-ui font-medium text-danger-900">
              {formatCurrency(summary.overdueOutstanding, summaryCurrency, { locale, numerals })}
            </div>
          </Card>
          <Card className="p-4">
            <Overline>{t("retentionTitle")}</Overline>
            <div className="num mt-1 text-ui font-medium">
              {summary.retentionCount > 0
                ? formatCurrency(summary.retentionOutstanding, summaryCurrency, { locale, numerals })
                : "—"}
            </div>
            {summary.retentionCount === 0 ? (
              <div className="text-caption text-muted-foreground">{t("retentionUnavailable")}</div>
            ) : null}
          </Card>
        </div>

        <InfoBanner tone="info">{t("receivableLimitsNote")}</InfoBanner>

        <div className="flex flex-wrap items-end gap-3">
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="recv-filter">
              {t("status")}
            </label>
            <Select
              id="recv-filter"
              className="h-9 w-40"
              value={receivedFilter}
              onChange={(e) => setReceivedFilter(e.target.value)}
            >
              <option value="">{t("all")}</option>
              <option value="open">{t("open")}</option>
              <option value="overdue">{t("overdue")}</option>
              <option value="received">{t("received")}</option>
            </Select>
          </div>
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="recv-from">
              {t("fromDate")}
            </label>
            <Input
              id="recv-from"
              type="date"
              className="h-9 w-40"
              value={fromDate}
              onChange={(e) => setFromDate(e.target.value)}
            />
          </div>
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="recv-to">
              {t("toDate")}
            </label>
            <Input
              id="recv-to"
              type="date"
              className="h-9 w-40"
              value={toDate}
              onChange={(e) => setToDate(e.target.value)}
            />
          </div>
        </div>

        {markTarget ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("recordReceipt")}</Overline>
            <div className="text-caption text-muted-foreground">{t("recordReceiptHint")}</div>
            <div className="grid gap-3 sm:grid-cols-2">
              <Field id="recv-mark-date" label={t("receivedDate")}>
                <Input
                  id="recv-mark-date"
                  type="date"
                  value={markDate}
                  onChange={(e) => setMarkDate(e.target.value)}
                />
              </Field>
              <Field id="recv-mark-amount" label={t("receivedAmount")}>
                <Input
                  id="recv-mark-amount"
                  type="number"
                  step="any"
                  min="0"
                  value={markAmount}
                  onChange={(e) => setMarkAmount(e.target.value)}
                />
              </Field>
            </div>
            <div className="flex justify-end gap-2">
              <Button variant="outline" size="sm" onClick={() => setMarkTarget(null)}>
                {t("cancel")}
              </Button>
              <Button
                size="sm"
                disabled={!markAmountValid || markMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  markMutation.mutate(
                    {
                      id: markTarget.id,
                      receivedDate: markDate,
                      receivedAmountBase: markAmountNumber,
                    },
                    {
                      onSuccess: () => {
                        setMarkTarget(null);
                        push(t("receivedOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("confirmReceived")}
              </Button>
            </div>
          </Card>
        ) : null}

        {query.isLoading ? (
          <div className="space-y-2" role="status">
            {[0, 1, 2].map((i) => (
              <Card key={i} className="h-16 animate-pulse" />
            ))}
          </div>
        ) : query.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : rows.length === 0 ? (
          <EmptyState title={t("noRows")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1100px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("expectedCollectionDate")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("source")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("expectedAmount")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("probability")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("collectedAmount")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("outstanding")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((r) => {
                    const receivedAmt = r.receivedAmountBase ?? 0;
                    const outstanding = Math.max(0, r.amountBase - receivedAmt);
                    const isOverdue = !r.received && r.expectedDate < today;
                    const rowCurrency = r.currency || currency;
                    const sourceHref = receivableSourceHref(r);
                    return (
                      <tr
                        key={r.id}
                        onClick={() => setSelectedId(r.id)}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selectedId === r.id ? "bg-hover" : ""}`}
                      >
                        <td className="px-3 py-2 text-muted-foreground">
                          <span>{formatDateValue(r.expectedDate, { locale, numerals })}</span>
                          {isOverdue ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("overdue")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="px-3 py-2">
                          {sourceHref ? (
                            <Link
                              href={sourceHref}
                              className="text-primary hover:underline"
                              onClick={(e) => e.stopPropagation()}
                            >
                              {sourceLabel(r.sourceType)}
                            </Link>
                          ) : (
                            <span>{sourceLabel(r.sourceType)}</span>
                          )}
                          <div className="text-caption text-muted-foreground">{r.sourceId}</div>
                        </td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(r.amountBase, rowCurrency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2 text-muted-foreground">
                          {formatNumber(r.probabilityPct, { locale, numerals })}% ({r.confidence})
                        </td>
                        <td className="px-3 py-2">
                          <div className="num">
                            {formatCurrency(receivedAmt, rowCurrency, { locale, numerals })}
                          </div>
                          {r.receivedDate ? (
                            <div className="text-caption text-muted-foreground">
                              {formatDateValue(r.receivedDate, { locale, numerals })}
                            </div>
                          ) : null}
                        </td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(outstanding, rowCurrency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2">
                          <StatusChip tone={r.received ? "ok" : isOverdue ? "danger" : "info"}>
                            {r.received ? t("received") : t("open")}
                          </StatusChip>
                        </td>
                        <td className="px-3 py-2" onClick={(e) => e.stopPropagation()}>
                          {!r.received && canManage ? (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => openMarkForm(r)}
                              disabled={markMutation.isPending}
                            >
                              {t("markReceived")}
                            </Button>
                          ) : null}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
        )}

        {selected ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("detailTitle")}</Overline>
            <div className="grid gap-3 text-ui sm:grid-cols-3 lg:grid-cols-6">
              <div>
                <span className="block text-caption text-muted-foreground">{t("expectedAmount")}</span>
                <span className="num font-medium">
                  {formatCurrency(selected.amountBase, selected.currency || currency, { locale, numerals })}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("collectedAmount")}</span>
                <span className="num">
                  {formatCurrency(selected.receivedAmountBase ?? 0, selected.currency || currency, { locale, numerals })}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("receivedDate")}</span>
                <span>
                  {selected.receivedDate
                    ? formatDateValue(selected.receivedDate, { locale, numerals })
                    : "—"}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("outstanding")}</span>
                <span className="num">
                  {formatCurrency(
                    Math.max(0, selected.amountBase - (selected.receivedAmountBase ?? 0)),
                    selected.currency || currency,
                    { locale, numerals },
                  )}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("probability")}</span>
                <span className="num">
                  {formatNumber(selected.probabilityPct, { locale, numerals })}% ({selected.confidence})
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("source")}</span>
                {receivableSourceHref(selected) ? (
                  <Link
                    href={receivableSourceHref(selected)!}
                    className="text-primary hover:underline"
                  >
                    {sourceLabel(selected.sourceType)}
                  </Link>
                ) : (
                  <span>{sourceLabel(selected.sourceType)}</span>
                )}
                <div className="text-caption text-muted-foreground">{selected.sourceId}</div>
              </div>
              {selected.notes ? (
                <div className="sm:col-span-3 lg:col-span-6">
                  <span className="block text-caption text-muted-foreground">{t("notes")}</span>
                  <span>{selected.notes}</span>
                </div>
              ) : null}
            </div>
            <div className="border-t border-border pt-3">
              <Overline>{t("collectionHistory")}</Overline>
              {(historyQuery.data ?? []).length > 0 ? (
                <ul className="mt-2 space-y-1 text-caption">
                  {historyQuery.data!.map((h) => (
                    <li key={h.id} className="flex flex-wrap items-center justify-between gap-2">
                      <span className="num">
                        {formatCurrency(h.amountBase, selected.currency || currency, { locale, numerals })}
                        {h.notes ? ` — ${h.notes}` : ""}
                      </span>
                      <span className="num text-muted-foreground">
                        {formatDateValue(h.receivedDate, { locale, numerals })}
                      </span>
                    </li>
                  ))}
                </ul>
              ) : (
                <div className="mt-1 text-caption text-muted-foreground">{t("collectionHistoryEmpty")}</div>
              )}
            </div>
          </Card>
        ) : null}

        {selected ? (
          <ReceivableActionsPanel
            receivable={selected}
            canManage={canManage}
            onUpdated={() => void query.refetch()}
          />
        ) : null}

        <ReceivablesExtras
          projectId={activeProjectId}
          currency={summaryCurrency}
          canManage={canManage}
        />
      </div>
    </>
  );
}
