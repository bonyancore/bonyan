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
import { formatCurrency, formatDateValue } from "@/lib/format";
import type { Payable } from "../api";
import { useMarkPayablePaid, usePayableHistory, usePayables } from "../queries";
import { CashNav } from "./cash-nav";

function payableSourceHref(p: Payable): string | null {
  if (p.sourceType === "supplier_invoice") {
    return `/procurement/supplier-invoices/${p.sourceId}`;
  }
  return null;
}

export function PayablesView() {
  const t = useTranslations("cashPayables");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.CASH_PAYABLE_VIEW);
  const canPlan = useCan(PERMISSIONS.CASH_PAYABLE_PLAN);
  const markMutation = useMarkPayablePaid();

  const [paidFilter, setPaidFilter] = useState<string>("");
  const [fromDate, setFromDate] = useState<string>("");
  const [toDate, setToDate] = useState<string>("");
  const [selected, setSelected] = useState<Payable | null>(null);
  const [markTarget, setMarkTarget] = useState<Payable | null>(null);
  const [markDate, setMarkDate] = useState<string>(() => new Date().toISOString().slice(0, 10));
  const [markAmount, setMarkAmount] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);

  const paidOnly =
    paidFilter === "paid" ? true : paidFilter === "open" ? false : undefined;
  const query = usePayables({
    projectId: activeProjectId ?? undefined,
    paidOnly,
    pageSize: 50,
  });
  const historyQuery = usePayableHistory(selected?.id);
  const currency = activeProject?.contractCurrency ?? "";
  const today = new Date().toISOString().slice(0, 10);

  const rows = useMemo(() => {
    return (query.data ?? []).filter((p) => {
      if (fromDate && p.dueDate < fromDate) return false;
      if (toDate && p.dueDate > toDate) return false;
      return true;
    });
  }, [query.data, fromDate, toDate]);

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

  const openMarkForm = (p: Payable) => {
    const outstanding = Math.max(0, p.amountBase - (p.paidAmountBase ?? 0));
    setMarkTarget(p);
    setMarkDate(today);
    setMarkAmount(String(outstanding));
    setActionError(null);
  };

  return (
    <>
      <CashNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <div className="flex flex-wrap items-end gap-3">
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="pay-filter">
              {t("status")}
            </label>
            <Select
              id="pay-filter"
              className="h-9 w-40"
              value={paidFilter}
              onChange={(e) => setPaidFilter(e.target.value)}
            >
              <option value="">{t("all")}</option>
              <option value="open">{t("open")}</option>
              <option value="paid">{t("paid")}</option>
            </Select>
          </div>
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="pay-from">
              {t("fromDate")}
            </label>
            <Input
              id="pay-from"
              type="date"
              className="h-9 w-40"
              value={fromDate}
              onChange={(e) => setFromDate(e.target.value)}
            />
          </div>
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="pay-to">
              {t("toDate")}
            </label>
            <Input
              id="pay-to"
              type="date"
              className="h-9 w-40"
              value={toDate}
              onChange={(e) => setToDate(e.target.value)}
            />
          </div>
        </div>

        {markTarget ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("recordPayment")}</Overline>
            <div className="grid gap-3 sm:grid-cols-2">
              <Field id="pay-mark-date" label={t("paidDate")}>
                <Input
                  id="pay-mark-date"
                  type="date"
                  value={markDate}
                  onChange={(e) => setMarkDate(e.target.value)}
                />
              </Field>
              <Field id="pay-mark-amount" label={t("paidAmount")}>
                <Input
                  id="pay-mark-amount"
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
                disabled={!markDate || !(Number(markAmount) > 0) || markMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  markMutation.mutate(
                    {
                      id: markTarget.id,
                      paidDate: markDate,
                      paidAmountBase: Number(markAmount),
                    },
                    {
                      onSuccess: () => {
                        setMarkTarget(null);
                        push(t("paidOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("confirmPaid")}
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
                    <th className="px-3 py-2 text-start font-medium">{t("outstanding")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("priority")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((p) => {
                    const paidAmt = p.paidAmountBase ?? 0;
                    const outstanding = Math.max(0, p.amountBase - paidAmt);
                    const isOverdue = !p.paid && p.dueDate < today;
                    const rowCurrency = p.currency || currency;
                    return (
                      <tr
                        key={p.id}
                        tabIndex={0}
                        onClick={() => setSelected(p)}
                        onKeyDown={(event) => {
                          if (event.target !== event.currentTarget) return;
                          if (event.key === "Enter" || event.key === " ") {
                            event.preventDefault();
                            setSelected(p);
                          }
                        }}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover focus-visible:bg-hover ${selected?.id === p.id ? "bg-hover" : ""}`}
                      >
                        <td className="px-3 py-2 text-muted-foreground">
                          <span>{formatDateValue(p.dueDate, { locale, numerals })}</span>
                          {isOverdue ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("overdue")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="px-3 py-2">{p.sourceType}</td>
                        <td className="num px-3 py-2">
                          {formatCurrency(p.amountBase, rowCurrency, { locale, numerals })}
                        </td>
                        <td className="num px-3 py-2">
                          {formatCurrency(outstanding, rowCurrency, { locale, numerals })}
                        </td>
                        <td className="num px-3 py-2">{p.priority}</td>
                        <td className="px-3 py-2">
                          <StatusChip tone={p.paid ? "ok" : isOverdue ? "danger" : "info"}>
                            {p.paid ? t("paid") : t("open")}
                          </StatusChip>
                        </td>
                        <td className="px-3 py-2" onClick={(e) => e.stopPropagation()}>
                          {!p.paid && canPlan ? (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => openMarkForm(p)}
                              disabled={markMutation.isPending}
                            >
                              {t("markPaid")}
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
            <div className="flex flex-wrap items-center justify-between gap-2">
              <Overline>{t("detailTitle")}</Overline>
              <div className="flex flex-wrap gap-3">
                {payableSourceHref(selected) ? (
                  <Link
                    href={payableSourceHref(selected)!}
                    className="text-caption font-medium text-primary hover:underline"
                  >
                    {t("viewInvoice")}
                  </Link>
                ) : null}
                <Link
                  href="/procurement/payment-batches"
                  className="text-caption font-medium text-primary hover:underline"
                >
                  {t("viewPaymentBatches")}
                </Link>
              </div>
            </div>
            <div className="grid gap-3 text-ui sm:grid-cols-4">
              <div>
                <span className="block text-caption text-muted-foreground">{t("amount")}</span>
                <span className="num font-medium">
                  {formatCurrency(selected.amountBase, selected.currency || currency, { locale, numerals })}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("paidAmount")}</span>
                <span className="num">
                  {formatCurrency(selected.paidAmountBase ?? 0, selected.currency || currency, { locale, numerals })}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("paymentTerms")}</span>
                <span>{selected.paymentTerms ?? "—"}</span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("source")}</span>
                <span>{selected.sourceType}</span>
              </div>
              {selected.notes ? (
                <div className="sm:col-span-4">
                  <span className="block text-caption text-muted-foreground">{t("notes")}</span>
                  <span>{selected.notes}</span>
                </div>
              ) : null}
            </div>

            {(historyQuery.data ?? []).length > 0 ? (
              <div className="border-t border-border pt-3">
                <Overline>{t("planHistory")}</Overline>
                <ul className="mt-2 space-y-1 text-caption">
                  {historyQuery.data!.map((h) => (
                    <li key={h.id} className="flex flex-wrap items-center justify-between gap-2">
                      <span>
                        {h.action} · {t("priority")} {h.priority}
                        {h.reason ? ` — ${h.reason}` : ""}
                      </span>
                      <span className="num text-muted-foreground">
                        {formatDateValue(h.createdAt, { locale, numerals })}
                      </span>
                    </li>
                  ))}
                </ul>
              </div>
            ) : null}
          </Card>
        ) : null}
      </div>
    </>
  );
}
