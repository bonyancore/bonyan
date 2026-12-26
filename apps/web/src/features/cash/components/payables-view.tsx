"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "@/i18n/navigation";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  createPaymentProposal,
  planPayable,
  proposePayable,
  type Payable,
} from "../api";
import { useMarkPayablePaid, usePayableHistory, usePayables } from "../queries";
import { CashNav } from "./cash-nav";
import { PayrollPlansPanel } from "./payroll-plans-panel";

function payableSourceHref(p: Payable): string | null {
  if (p.sourceType === "supplier_invoice") {
    return `/procurement/supplier-invoices/${p.sourceId}`;
  }
  return null;
}

export function PayablesView() {
  const t = useTranslations("cashPayables");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();
  const qc = useQueryClient();

  const canView = useCan(PERMISSIONS.CASH_PAYABLE_VIEW);
  const canPlan = useCan(PERMISSIONS.CASH_PAYABLE_PLAN);
  const canPropose = useCan(PERMISSIONS.CASH_PAYABLE_PROPOSE);
  const markMutation = useMarkPayablePaid();

  const today = new Date().toISOString().slice(0, 10);
  const [paidFilter, setPaidFilter] = useState<string>("");
  const [fromDate, setFromDate] = useState<string>("");
  const [toDate, setToDate] = useState<string>("");
  const [selected, setSelected] = useState<Payable | null>(null);
  const [markTarget, setMarkTarget] = useState<Payable | null>(null);
  const [markDate, setMarkDate] = useState<string>(today);
  const [markAmount, setMarkAmount] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);

  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [proposalOpen, setProposalOpen] = useState(false);
  const [proposalLabel, setProposalLabel] = useState("");
  const [proposalDate, setProposalDate] = useState(today);
  const [proposalNotes, setProposalNotes] = useState("");
  const [proposalError, setProposalError] = useState<string | null>(null);

  const [planMode, setPlanMode] = useState<"propose" | "plan" | null>(null);
  const [planTarget, setPlanTarget] = useState<Payable | null>(null);
  const [planDate, setPlanDate] = useState(today);
  const [planPriority, setPlanPriority] = useState("1");
  const [planReason, setPlanReason] = useState("");
  const [planError, setPlanError] = useState<string | null>(null);

  const paidOnly =
    paidFilter === "paid" ? true : paidFilter === "open" ? false : undefined;
  const query = usePayables({
    projectId: activeProjectId ?? undefined,
    paidOnly,
    pageSize: 50,
  });
  const historyQuery = usePayableHistory(selected?.id);
  const currency = activeProject?.contractCurrency ?? "";

  const rows = useMemo(() => {
    return (query.data ?? []).filter((p) => {
      if (fromDate && p.dueDate < fromDate) return false;
      if (toDate && p.dueDate > toDate) return false;
      return true;
    });
  }, [query.data, fromDate, toDate]);

  const openRows = useMemo(() => rows.filter((p) => !p.paid), [rows]);
  const selectedRows = useMemo(
    () => openRows.filter((p) => selectedIds.has(p.id)),
    [openRows, selectedIds],
  );
  const selectedTotal = useMemo(
    () => selectedRows.reduce((acc, p) => acc + Math.max(0, p.amountBase - (p.paidAmountBase ?? 0)), 0),
    [selectedRows],
  );

  const invalidatePayables = () => {
    void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "cash") });
    void query.refetch();
  };

  const proposeOrPlanMutation = useMutation({
    mutationFn: async () => {
      if (!planTarget || !planMode) {
        return;
      }
      const priority = Number(planPriority) || 1;
      if (planMode === "propose") {
        await proposePayable(planTarget.id, {
          priority,
          proposedPayDate: planDate,
          plannedPayReason: planReason.trim() || null,
        });
      } else {
        await planPayable(planTarget.id, {
          priority,
          plannedPayDate: planDate,
          plannedPayReason: planReason.trim() || null,
          confirm: true,
        });
      }
    },
    onSuccess: () => {
      setPlanMode(null);
      setPlanTarget(null);
      setPlanReason("");
      setPlanError(null);
      push(planMode === "propose" ? t("proposedOk") : t("plannedOk"), "ok");
      invalidatePayables();
    },
    onError: (err) => setPlanError(tErrors(resolveErrorKey(err))),
  });

  const proposalMutation = useMutation({
    mutationFn: () =>
      createPaymentProposal({
        projectId: activeProjectId!,
        label: proposalLabel.trim(),
        currency: currency || selectedRows[0]?.currency || "SAR",
        proposedDate: proposalDate,
        notes: proposalNotes.trim() || null,
        items: selectedRows.map((p) => ({
          payableId: p.id,
          proposedAmount: Math.max(0, p.amountBase - (p.paidAmountBase ?? 0)),
          proposedPayDate: proposalDate,
          priority: p.priority,
        })),
      }),
    onSuccess: () => {
      setProposalOpen(false);
      setProposalLabel("");
      setProposalNotes("");
      setProposalError(null);
      setSelectedIds(new Set());
      push(t("proposalCreatedOk"), "ok");
      invalidatePayables();
    },
    onError: (err) => setProposalError(tErrors(resolveErrorKey(err))),
  });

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

  const openPlanDialog = (p: Payable, mode: "propose" | "plan") => {
    setPlanTarget(p);
    setPlanMode(mode);
    setPlanDate(p.dueDate || today);
    setPlanPriority(String(p.priority || 1));
    setPlanReason("");
    setPlanError(null);
  };

  const toggleRow = (id: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const allOpenSelected = openRows.length > 0 && openRows.every((p) => selectedIds.has(p.id));
  const toggleAllOpen = () => {
    if (allOpenSelected) {
      setSelectedIds(new Set());
    } else {
      setSelectedIds(new Set(openRows.map((p) => p.id)));
    }
  };

  const showSelection = canPlan || canPropose;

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

        {showSelection && selectedRows.length > 0 ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-primary p-3">
            <div className="flex flex-wrap items-center gap-3 text-ui">
              <span className="font-medium text-foreground">
                {t("selectedCount", { count: selectedRows.length })}
              </span>
              <span className="num text-muted-foreground">
                {formatCurrency(selectedTotal, currency || selectedRows[0]?.currency || "", {
                  locale,
                  numerals,
                })}
              </span>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <Button size="sm" variant="ghost" onClick={() => setSelectedIds(new Set())}>
                {t("clearSelection")}
              </Button>
              <Button
                size="sm"
                onClick={() => {
                  setProposalError(null);
                  setProposalOpen(true);
                }}
              >
                {t("createProposal")}
              </Button>
            </div>
          </Card>
        ) : null}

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
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : rows.length === 0 ? (
          <EmptyState title={t("noRows")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    {showSelection ? (
                      <th className="w-10 px-3 py-2 text-start">
                        <input
                          type="checkbox"
                          className="h-4 w-4 rounded border-border accent-primary"
                          aria-label={t("selectAll")}
                          checked={allOpenSelected}
                          onChange={toggleAllOpen}
                        />
                      </th>
                    ) : null}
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
                        onClick={() => setSelected(p)}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selected?.id === p.id ? "bg-hover" : ""}`}
                      >
                        {showSelection ? (
                          <td className="px-3 py-2" onClick={(e) => e.stopPropagation()}>
                            {!p.paid ? (
                              <input
                                type="checkbox"
                                className="h-4 w-4 rounded border-border accent-primary"
                                aria-label={p.sourceId}
                                checked={selectedIds.has(p.id)}
                                onChange={() => toggleRow(p.id)}
                              />
                            ) : null}
                          </td>
                        ) : null}
                        <td className="px-3 py-2 text-muted-foreground">
                          <span>{formatDateValue(p.dueDate, { locale, numerals })}</span>
                          {isOverdue ? (
                            <Chip tone="danger" marker={false} className="ms-2">
                              {t("overdue")}
                            </Chip>
                          ) : null}
                        </td>
                        <td className="px-3 py-2">{p.sourceType}</td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(p.amountBase, rowCurrency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(outstanding, rowCurrency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2"><span className="num">{p.priority}</span></td>
                        <td className="px-3 py-2">
                          <StatusChip tone={p.paid ? "ok" : isOverdue ? "danger" : "info"}>
                            {p.paid ? t("paid") : t("open")}
                          </StatusChip>
                        </td>
                        <td className="px-3 py-2" onClick={(e) => e.stopPropagation()}>
                          {!p.paid ? (
                            <div className="flex flex-wrap gap-1.5">
                              {canPropose ? (
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  onClick={() => openPlanDialog(p, "propose")}
                                >
                                  {t("propose")}
                                </Button>
                              ) : null}
                              {canPlan ? (
                                <Button
                                  size="sm"
                                  variant="outline"
                                  onClick={() => openPlanDialog(p, "plan")}
                                >
                                  {t("plan")}
                                </Button>
                              ) : null}
                              {canPlan ? (
                                <Button
                                  size="sm"
                                  variant="outline"
                                  onClick={() => openMarkForm(p)}
                                  disabled={markMutation.isPending}
                                >
                                  {t("markPaid")}
                                </Button>
                              ) : null}
                            </div>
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

        <PayrollPlansPanel
          projectId={activeProjectId ?? undefined}
          currency={currency || rows[0]?.currency || "SAR"}
          canManage={canPlan || canPropose}
        />
      </div>

      <ConfirmDialog
        open={Boolean(planMode && planTarget)}
        onOpenChange={(open) => {
          if (!open) {
            setPlanMode(null);
            setPlanTarget(null);
          }
        }}
        title={planMode === "propose" ? t("proposeTitle") : t("planTitle")}
        confirmLabel={planMode === "propose" ? t("propose") : t("plan")}
        cancelLabel={tCommon("cancel")}
        loading={proposeOrPlanMutation.isPending}
        disabled={!planDate}
        onConfirm={() => proposeOrPlanMutation.mutate()}
      >
        <div className="space-y-3">
          {planError ? <InfoBanner tone="danger">{planError}</InfoBanner> : null}
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="pay-plan-date" label={t("payDate")} required>
              <Input id="pay-plan-date" type="date" value={planDate} onChange={(e) => setPlanDate(e.target.value)} />
            </Field>
            <Field id="pay-plan-priority" label={t("priority")}>
              <Input
                id="pay-plan-priority"
                type="number"
                min="1"
                className="num"
                value={planPriority}
                onChange={(e) => setPlanPriority(e.target.value)}
              />
            </Field>
          </div>
          <Field id="pay-plan-reason" label={t("reason")}>
            <Textarea id="pay-plan-reason" value={planReason} onChange={(e) => setPlanReason(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={proposalOpen}
        onOpenChange={setProposalOpen}
        title={t("createProposalTitle")}
        confirmLabel={t("createProposal")}
        cancelLabel={tCommon("cancel")}
        loading={proposalMutation.isPending}
        disabled={!proposalLabel.trim() || !proposalDate || selectedRows.length === 0}
        onConfirm={() => proposalMutation.mutate()}
      >
        <div className="space-y-3">
          {proposalError ? <InfoBanner tone="danger">{proposalError}</InfoBanner> : null}
          <Field id="prop-label" label={t("proposalLabel")} required>
            <Input id="prop-label" value={proposalLabel} onChange={(e) => setProposalLabel(e.target.value)} />
          </Field>
          <Field id="prop-date" label={t("proposedDate")} required>
            <Input id="prop-date" type="date" value={proposalDate} onChange={(e) => setProposalDate(e.target.value)} />
          </Field>
          <Field id="prop-notes" label={t("notes")}>
            <Textarea id="prop-notes" value={proposalNotes} onChange={(e) => setProposalNotes(e.target.value)} />
          </Field>
          <p className="text-caption text-muted-foreground">
            {t("selectedCount", { count: selectedRows.length })} ·{" "}
            <span className="num">
              {formatCurrency(selectedTotal, currency || selectedRows[0]?.currency || "", {
                locale,
                numerals,
              })}
            </span>
          </p>
        </div>
      </ConfirmDialog>
    </>
  );
}
