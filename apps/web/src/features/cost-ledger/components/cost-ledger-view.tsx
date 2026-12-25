"use client";

import { useState } from "react";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Layers } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useCan } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { CostNav } from "@/features/budgets/components/cost-nav";
import { useCostPeriods } from "@/features/cost-periods/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { useAllProjectWorkPackages } from "@/features/work-packages/queries";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Textarea } from "@/components/ui/field";
import { useToast } from "@/components/ui/toast";
import { tenantQueryKey } from "@/features/tenancy";
import {
  createManualAccrual,
  listPostingSuspense,
  reclassifyLedgerEntry,
  replayPostingSuspense,
  type LedgerEntry,
} from "../api";
import { useCostLedgerList, useCostLedgerSummary, useCostLedgerUnallocated } from "../queries";

type Tab = "summary" | "entries" | "unallocated" | "suspense";

function sourceHrefFor(entry: LedgerEntry): string | null {
  switch (entry.sourceType) {
    case "purchase_order":
      return `/procurement/purchase-orders/${entry.sourceId}`;
    case "goods_receipt":
      return `/procurement/goods-receipts/${entry.sourceId}`;
    case "supplier_invoice":
      return `/procurement/supplier-invoices/${entry.sourceId}`;
    case "payment":
      return `/procurement/payment-batches/${entry.sourceId}`;
    case "return_note":
      return `/procurement/return-notes/${entry.sourceId}`;
    default:
      return null;
  }
}

export function CostLedgerView() {
  const t = useTranslations("costLedger");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_LEDGER_VIEW);
  const canPrepare = useCan(PERMISSIONS.COST_PERIOD_PREPARE);
  const canViewWps = useCan("core.work_package.view");
  const qc = useQueryClient();
  const { push } = useToast();
  const tenantId = user?.tenantId;

  const [accrualOpen, setAccrualOpen] = useState(false);
  const [accrualAmount, setAccrualAmount] = useState("");
  const [accrualDate, setAccrualDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [accrualReason, setAccrualReason] = useState("");
  const [accrualError, setAccrualError] = useState<string | null>(null);

  const [reclassifyOpen, setReclassifyOpen] = useState(false);
  const [reclassifyWpId, setReclassifyWpId] = useState("");
  const [reclassifyCcId, setReclassifyCcId] = useState("");
  const [reclassifyReason, setReclassifyReason] = useState("");
  const [reclassifyError, setReclassifyError] = useState<string | null>(null);

  const searchParams = useSearchParams();
  const workPackageId = searchParams.get("workPackageId") ?? undefined;
  const costCodeId = searchParams.get("costCodeId") ?? undefined;
  const initialMeasure = searchParams.get("measure") ?? "";
  const [tab, setTab] = useState<Tab>(workPackageId || costCodeId ? "entries" : "summary");
  const [measureFilter, setMeasureFilter] = useState<string>(initialMeasure);
  const [periodFilter, setPeriodFilter] = useState<string>("");
  const [fromDate, setFromDate] = useState<string>("");
  const [toDate, setToDate] = useState<string>("");
  const [cursor, setCursor] = useState<string | undefined>(undefined);
  const [selectedEntry, setSelectedEntry] = useState<LedgerEntry | null>(null);

  const periodsQuery = useCostPeriods(activeProjectId ?? undefined);
  const wpQuery = useAllProjectWorkPackages(activeProjectId ?? undefined, Boolean(canViewWps && activeProjectId));
  const ccQuery = useCostCodeTree();
  const summaryQuery = useCostLedgerSummary(
    activeProjectId ?? undefined,
    periodFilter || undefined,
  );
  const unallocatedQuery = useCostLedgerUnallocated(
    activeProjectId ?? undefined,
    periodFilter || undefined,
  );
  const listQuery = useCostLedgerList({
    projectId: activeProjectId ?? undefined,
    workPackageId,
    costCodeId,
    measure: measureFilter || undefined,
    periodId: periodFilter || undefined,
    from: fromDate || undefined,
    to: toDate || undefined,
    cursor,
    limit: 50,
  });

  const currency = summaryQuery.data?.currency ?? activeProject?.contractCurrency ?? "";

  const suspenseQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cost-posting-suspense", activeProjectId ?? ""),
    queryFn: ({ signal }) => listPostingSuspense(activeProjectId ?? undefined, signal),
    enabled: Boolean(tenantId && activeProjectId && canView && tab === "suspense"),
  });

  const accrualMutation = useMutation({
    mutationFn: () =>
      createManualAccrual({
        projectId: activeProjectId!,
        workPackageId: null,
        costCodeId: null,
        amount: Number(accrualAmount) || 0,
        currency: currency || "SAR",
        fxRate: null,
        postingDate: accrualDate,
        reason: accrualReason.trim(),
      }),
    onSuccess: () => {
      setAccrualOpen(false);
      setAccrualAmount("");
      setAccrualReason("");
      setAccrualError(null);
      void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "cost-ledger") });
      void summaryQuery.refetch();
      void listQuery.refetch();
    },
    onError: (err) => setAccrualError(tErrors(resolveErrorKey(err))),
  });

  const replaySuspenseMutation = useMutation({
    mutationFn: (suspenseId: string) => replayPostingSuspense(suspenseId),
    onSuccess: () => {
      void suspenseQuery.refetch();
    },
  });

  const reclassifyMutation = useMutation({
    mutationFn: () =>
      reclassifyLedgerEntry(selectedEntry!.id, {
        targetWorkPackageId: reclassifyWpId || null,
        targetCostCodeId: reclassifyCcId || null,
        reason: reclassifyReason.trim(),
      }),
    onSuccess: () => {
      setReclassifyOpen(false);
      setReclassifyReason("");
      setReclassifyError(null);
      setSelectedEntry(null);
      push(t("reclassifyOk"), "ok");
      void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "cost-ledger") });
      void summaryQuery.refetch();
      void listQuery.refetch();
    },
    onError: (err) => setReclassifyError(tErrors(resolveErrorKey(err))),
  });

  const entries = listQuery.data?.items ?? [];
  const nextCursor = listQuery.data?.nextCursor ?? null;

  if (!canView) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <CostNav />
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
      <CostNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canPrepare && activeProjectId ? (
            <Button size="sm" onClick={() => { setAccrualError(null); setAccrualOpen(true); }}>
              {t("manualAccrual")}
            </Button>
          ) : null
        }
      />

      <ConfirmDialog
        open={accrualOpen}
        onOpenChange={setAccrualOpen}
        title={t("manualAccrualTitle")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={accrualMutation.isPending}
        disabled={!accrualAmount.trim() || !accrualReason.trim()}
        onConfirm={() => accrualMutation.mutate()}
      >
        <div className="space-y-3">
          {accrualError ? <InfoBanner tone="danger">{accrualError}</InfoBanner> : null}
          <Field id="accrual-amount" label={t("amountBase")} required>
            <Input
              id="accrual-amount"
              type="number"
              className="num"
              value={accrualAmount}
              onChange={(e) => setAccrualAmount(e.target.value)}
            />
          </Field>
          <Field id="accrual-date" label={t("postingDate")} required>
            <Input
              id="accrual-date"
              type="date"
              value={accrualDate}
              onChange={(e) => setAccrualDate(e.target.value)}
            />
          </Field>
          <Field id="accrual-reason" label={t("reason")} required>
            <Textarea
              id="accrual-reason"
              value={accrualReason}
              onChange={(e) => setAccrualReason(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={reclassifyOpen}
        onOpenChange={setReclassifyOpen}
        title={t("reclassifyTitle")}
        confirmLabel={t("reclassifyAction")}
        cancelLabel={tCommon("cancel")}
        loading={reclassifyMutation.isPending}
        disabled={!selectedEntry || !reclassifyReason.trim() || (!reclassifyWpId && !reclassifyCcId)}
        onConfirm={() => reclassifyMutation.mutate()}
      >
        <div className="space-y-3">
          {reclassifyError ? <InfoBanner tone="danger">{reclassifyError}</InfoBanner> : null}
          <Field id="reclassify-wp" label={t("workPackage")}>
            <Select
              id="reclassify-wp"
              value={reclassifyWpId}
              onChange={(e) => setReclassifyWpId(e.target.value)}
            >
              <option value="">{t("keepUnchanged")}</option>
              {(wpQuery.data ?? []).map((wp) => (
                <option key={wp.id} value={wp.id}>
                  {wp.code}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="reclassify-cc" label={t("costCode")}>
            <Select
              id="reclassify-cc"
              value={reclassifyCcId}
              onChange={(e) => setReclassifyCcId(e.target.value)}
            >
              <option value="">{t("keepUnchanged")}</option>
              {(ccQuery.data?.data ?? []).map((cc) => (
                <option key={cc.id} value={cc.id}>
                  {cc.code}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="reclassify-reason" label={t("reason")} required>
            <Textarea
              id="reclassify-reason"
              value={reclassifyReason}
              onChange={(e) => setReclassifyReason(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>

      <div className="flex flex-wrap gap-2 border-b border-border">
        {(["summary", "entries", "unallocated", "suspense"] as Tab[]).map((value) => (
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
            <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => summaryQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(summaryQuery.error))}</InfoBanner>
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
          <div className="flex flex-wrap items-end gap-3">
            {workPackageId || costCodeId ? (
              <div className="flex items-center gap-2 rounded border border-primary/40 px-2 py-1 text-caption">
                <span>
                  {workPackageId ? `${t("workPackage")}: ${workPackageId}` : `${t("costCode")}: ${costCodeId}`}
                </span>
                <Link href="/cost/ledger" className="font-medium text-primary hover:underline">
                  {t("clearDrillDown")}
                </Link>
              </div>
            ) : null}
            <div>
              <label className="mb-1 block text-caption text-muted-foreground" htmlFor="measure-filter">
                {t("measure")}
              </label>
              <Select
                id="measure-filter"
                className="h-9 w-40"
                value={measureFilter}
                onChange={(e) => {
                  setCursor(undefined);
                  setMeasureFilter(e.target.value);
                }}
              >
                <option value="">{t("allMeasures")}</option>
                {["committed", "accrued", "invoiced", "paid"].map((m) => (
                  <option key={m} value={m.toUpperCase()}>
                    {t(m as never)}
                  </option>
                ))}
              </Select>
            </div>

            <div>
              <label className="mb-1 block text-caption text-muted-foreground" htmlFor="period-filter">
                {t("period")}
              </label>
              <Select
                id="period-filter"
                className="h-9 w-40"
                value={periodFilter}
                onChange={(e) => {
                  setCursor(undefined);
                  setPeriodFilter(e.target.value);
                }}
              >
                <option value="">{t("allPeriods")}</option>
                {(periodsQuery.data ?? []).map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.year}-{String(p.month).padStart(2, "0")}
                  </option>
                ))}
              </Select>
            </div>

            <div>
              <label className="mb-1 block text-caption text-muted-foreground" htmlFor="from-date">
                {t("fromDate")}
              </label>
              <Input
                id="from-date"
                type="date"
                className="h-9 w-40"
                value={fromDate}
                onChange={(e) => {
                  setCursor(undefined);
                  setFromDate(e.target.value);
                }}
              />
            </div>

            <div>
              <label className="mb-1 block text-caption text-muted-foreground" htmlFor="to-date">
                {t("toDate")}
              </label>
              <Input
                id="to-date"
                type="date"
                className="h-9 w-40"
                value={toDate}
                onChange={(e) => {
                  setCursor(undefined);
                  setToDate(e.target.value);
                }}
              />
            </div>
          </div>

          {listQuery.isLoading && entries.length === 0 ? (
            <div className="space-y-2" role="status">
              {[0, 1, 2].map((i) => (
                <Card key={i} className="h-16 animate-pulse" />
              ))}
            </div>
          ) : listQuery.isError ? (
            <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => listQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(listQuery.error))}</InfoBanner>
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
                      <tr
                        key={e.id}
                        onClick={() => setSelectedEntry(e)}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selectedEntry?.id === e.id ? "bg-hover" : ""}`}
                      >
                        <td className="px-3 py-2 text-muted-foreground">
                          {formatDateValue(e.postingDate, { locale, numerals })}
                        </td>
                        <td className="px-3 py-2">{e.measure}</td>
                        <td className="px-3 py-2">{e.costCategory ?? "—"}</td>
                        <td className="px-3 py-2 text-muted-foreground" onClick={(ev) => ev.stopPropagation()}>
                          {sourceHrefFor(e) ? (
                            <Link href={sourceHrefFor(e)!} className="text-primary hover:underline">
                              {e.sourceType}
                            </Link>
                          ) : (
                            e.sourceType
                          )}
                        </td>
                        <td className="num px-3 py-2">
                          {formatCurrency(e.amountBase, currency, { locale, numerals })}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              {(cursor || nextCursor) ? (
                <div className="flex justify-end gap-2">
                  {cursor ? (
                    <Button size="sm" variant="outline" onClick={() => setCursor(undefined)}>
                      {t("firstPage")}
                    </Button>
                  ) : null}
                  {nextCursor ? (
                    <Button size="sm" variant="outline" onClick={() => setCursor(nextCursor)}>
                      {t("nextPage")}
                    </Button>
                  ) : null}
                </div>
              ) : null}

              {selectedEntry ? (
                <Card className="space-y-3 border-s-4 border-primary p-4">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <Overline>{t("entryDetail")}</Overline>
                    <div className="flex flex-wrap items-center gap-2">
                      {canPrepare ? (
                        <Button
                          size="sm"
                          variant="outline"
                          onClick={() => {
                            setReclassifyWpId(selectedEntry.workPackageId ?? "");
                            setReclassifyCcId(selectedEntry.costCodeId ?? "");
                            setReclassifyReason("");
                            setReclassifyError(null);
                            setReclassifyOpen(true);
                          }}
                        >
                          {t("reclassifyAction")}
                        </Button>
                      ) : null}
                      {sourceHrefFor(selectedEntry) ? (
                        <Link
                          href={sourceHrefFor(selectedEntry)!}
                          className="text-caption font-medium text-primary hover:underline"
                        >
                          {t("viewSourceDocument")}
                        </Link>
                      ) : null}
                    </div>
                  </div>
                  <div className="grid gap-2 text-ui sm:grid-cols-3">
                    <div>
                      <span className="block text-caption text-muted-foreground">{t("postingKey")}</span>
                      <span className="num">{selectedEntry.postingKey}</span>
                    </div>
                    <div>
                      <span className="block text-caption text-muted-foreground">{t("entryKind")}</span>
                      <span>{selectedEntry.entryKind}</span>
                    </div>
                    <div>
                      <span className="block text-caption text-muted-foreground">{t("fxRate")}</span>
                      <span className="num">{formatNumber(selectedEntry.fxRate, { locale, numerals })}</span>
                    </div>
                    <div>
                      <span className="block text-caption text-muted-foreground">{t("vatAmountBase")}</span>
                      <span className="num">
                        {formatCurrency(selectedEntry.vatAmountBase, currency, { locale, numerals })}
                      </span>
                    </div>
                    <div>
                      <span className="block text-caption text-muted-foreground">{t("sourceType")}</span>
                      <span>{selectedEntry.sourceType}</span>
                    </div>
                    {selectedEntry.reason ? (
                      <div className="sm:col-span-3">
                        <span className="block text-caption text-muted-foreground">{t("reason")}</span>
                        <span>{selectedEntry.reason}</span>
                      </div>
                    ) : null}
                  </div>
                </Card>
              ) : null}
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
            <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => unallocatedQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(unallocatedQuery.error))}</InfoBanner>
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

      {tab === "suspense" ? (
        <Card className="space-y-4 p-5">
          {suspenseQuery.isLoading ? (
            <Card className="h-24 animate-pulse" />
          ) : suspenseQuery.isError ? (
            <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => suspenseQuery.refetch()}>{tCommon("retry")}</Button>}>
              {tErrors(resolveErrorKey(suspenseQuery.error))}
            </InfoBanner>
          ) : (suspenseQuery.data ?? []).length === 0 ? (
            <EmptyState title={t("noSuspense")} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("sourceType")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("errorLabel")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("statusLabel")}</th>
                    {canPrepare ? (
                      <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
                    ) : null}
                  </tr>
                </thead>
                <tbody>
                  {(suspenseQuery.data ?? []).map((item) => (
                    <tr key={item.id} className="border-b border-border last:border-0">
                      <td className="px-3 py-2">{item.sourceType ?? "—"}</td>
                      <td className="px-3 py-2 text-caption text-danger-900">
                        {item.errorMessage ?? item.errorCode ?? "—"}
                      </td>
                      <td className="px-3 py-2">{item.status ?? "—"}</td>
                      {canPrepare ? (
                        <td className="px-3 py-2 text-end">
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={replaySuspenseMutation.isPending}
                            onClick={() => replaySuspenseMutation.mutate(item.id)}
                          >
                            {t("replay")}
                          </Button>
                        </td>
                      ) : null}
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