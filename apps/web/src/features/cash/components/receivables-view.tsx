"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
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
import { useMarkReceivableReceived, useReceivables } from "../queries";
import { CashNav } from "./cash-nav";

export function ReceivablesView() {
  const t = useTranslations("cashReceivables");
  const tErrors = useTranslations("errors");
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
  const [selected, setSelected] = useState<Receivable | null>(null);
  const [markTarget, setMarkTarget] = useState<Receivable | null>(null);
  const [markDate, setMarkDate] = useState<string>(() => new Date().toISOString().slice(0, 10));
  const [markAmount, setMarkAmount] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);

  const receivedOnly =
    receivedFilter === "received" ? true : receivedFilter === "open" ? false : undefined;
  const query = useReceivables({
    projectId: activeProjectId ?? undefined,
    receivedOnly,
    pageSize: 50,
  });
  const currency = activeProject?.contractCurrency ?? "";
  const today = new Date().toISOString().slice(0, 10);

  const rows = useMemo(() => {
    return (query.data ?? []).filter((r) => {
      if (fromDate && r.expectedDate < fromDate) return false;
      if (toDate && r.expectedDate > toDate) return false;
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

  const openMarkForm = (r: Receivable) => {
    const outstanding = Math.max(0, r.amountBase - (r.receivedAmountBase ?? 0));
    setMarkTarget(r);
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
                disabled={!markDate || !(Number(markAmount) > 0) || markMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  markMutation.mutate(
                    {
                      id: markTarget.id,
                      receivedDate: markDate,
                      receivedAmountBase: Number(markAmount),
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
          <InfoBanner tone="danger">{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : rows.length === 0 ? (
          <EmptyState title={t("noRows")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("expectedDate")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("source")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("amount")}</th>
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
                    return (
                      <tr
                        key={r.id}
                        tabIndex={0}
                        onClick={() => setSelected(r)}
                        onKeyDown={(event) => {
                          if (event.target !== event.currentTarget) return;
                          if (event.key === "Enter" || event.key === " ") {
                            event.preventDefault();
                            setSelected(r);
                          }
                        }}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover focus-visible:bg-hover ${selected?.id === r.id ? "bg-hover" : ""}`}
                      >
                        <td className="px-3 py-2 text-muted-foreground">
                          <span>{formatDateValue(r.expectedDate, { locale, numerals })}</span>
                          {isOverdue ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("overdue")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="px-3 py-2">{r.sourceType}</td>
                        <td className="num px-3 py-2">
                          {formatCurrency(r.amountBase, rowCurrency, { locale, numerals })}
                        </td>
                        <td className="num px-3 py-2">
                          {formatCurrency(outstanding, rowCurrency, { locale, numerals })}
                        </td>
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
            <div className="grid gap-3 text-ui sm:grid-cols-4">
              <div>
                <span className="block text-caption text-muted-foreground">{t("amount")}</span>
                <span className="num font-medium">
                  {formatCurrency(selected.amountBase, selected.currency || currency, { locale, numerals })}
                </span>
              </div>
              <div>
                <span className="block text-caption text-muted-foreground">{t("receivedAmount")}</span>
                <span className="num">
                  {formatCurrency(selected.receivedAmountBase ?? 0, selected.currency || currency, { locale, numerals })}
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
                <span>{selected.sourceType}</span>
              </div>
              {selected.notes ? (
                <div className="sm:col-span-4">
                  <span className="block text-caption text-muted-foreground">{t("notes")}</span>
                  <span>{selected.notes}</span>
                </div>
              ) : null}
            </div>
          </Card>
        ) : null}
      </div>
    </>
  );
}
