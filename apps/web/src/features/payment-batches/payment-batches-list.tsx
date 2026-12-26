"use client";

import { useState, useMemo } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input, Select } from "@/components/ui/field";
import { Pagination } from "@/components/ui/pagination";
import { Link } from "@/i18n/navigation";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { listPaymentBatches, submitPaymentBatch, releasePaymentBatch, cancelPaymentBatch, type PaymentBatchSummary } from "./api";
import { PaymentBatchCreateForm } from "./payment-batch-create-form";
import { listSuppliers } from "@/features/suppliers/api";

export function PaymentBatchesList() {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.PAYMENT_BATCH_VIEW);
  const canCreate = useCan(PERMISSIONS.PAYMENT_BATCH_CREATE);
  const canRelease = useCan(PERMISSIONS.PAYMENT_BATCH_RELEASE);
  const canCancel = useCan(PERMISSIONS.PAYMENT_BATCH_CANCEL);
  const suppliersQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers-list"),
    queryFn: ({ signal }) => listSuppliers(undefined, undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 60 * 1000,
  });

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [cancelTarget, setCancelTarget] = useState<PaymentBatchSummary | null>(null);
  const [cancelReason, setCancelReason] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [statusFilter, setStatusFilter] = useState("");
  const [search, setSearch] = useState("");
  const [supplierFilter, setSupplierFilter] = useState("");
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId, page, pageSize, statusFilter, supplierFilter, fromDate, toDate),
    queryFn: ({ signal }) =>
      listPaymentBatches({ projectId: activeProjectId!, page, pageSize, status: statusFilter || undefined, supplierId: supplierFilter || undefined, scheduledFrom: fromDate || undefined, scheduledTo: toDate || undefined }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const submitMutation = useMutation({
    mutationFn: (r: PaymentBatchSummary) => submitPaymentBatch(r.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId) });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const releaseMutation = useMutation({
    mutationFn: (r: PaymentBatchSummary) => releasePaymentBatch(r.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId) });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const cancelMutation = useMutation({
    mutationFn: () => cancelPaymentBatch(cancelTarget!.id, cancelReason),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId) });
      setCancelTarget(null);
      setCancelReason("");
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows = useMemo(() => {
    const allRows = data?.items ?? [];
    const q = search.trim().toLowerCase();
    if (!q) return allRows;
    return allRows.filter((r) =>
      r.batchNumber.toLowerCase().includes(q) || r.status.toLowerCase().includes(q) || r.currency.toLowerCase().includes(q),
    );
  }, [data, search]);

  if (!canView) return null;

  const busy = submitMutation.isPending || releaseMutation.isPending;

  return (
    <div className="space-y-4">
      {canCreate ? (
        <div className="flex justify-end">
          <Button size="sm" onClick={() => setShowCreate((v) => !v)}>
            {showCreate ? tCommon("cancel") : tCommon("add")}
          </Button>
        </div>
      ) : null}
      {showCreate ? (
        <PaymentBatchCreateForm onDone={() => setShowCreate(false)} />
      ) : null}
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <div className="flex flex-wrap items-center gap-2">
        <Select
          className="h-9 w-44"
          value={statusFilter}
          onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }}
          aria-label="Status"
        >
          <option value="">All statuses</option>
          {["draft","pending_approval","approved","released","partly_executed","executed","cancelled"].map((s) => (
            <option key={s} value={s}>{s.replace(/_/g, " ")}</option>
          ))}
        </Select>
        <Select
          className="h-9 w-44"
          value={supplierFilter}
          onChange={(e) => { setSupplierFilter(e.target.value); setPage(1); }}
          aria-label="Supplier"
        >
          <option value="">All suppliers</option>
          {(suppliersQuery.data ?? []).map((s) => (
            <option key={s.partyId} value={s.partyId}>
              {s.nameEn ?? s.nameAr ?? s.partyId}
            </option>
          ))}
        </Select>
        <Input
          type="date"
          className="h-9 w-40"
          value={fromDate}
          onChange={(e) => { setFromDate(e.target.value); setPage(1); }}
          aria-label="From date"
        />
        <Input
          type="date"
          className="h-9 w-40"
          value={toDate}
          onChange={(e) => { setToDate(e.target.value); setPage(1); }}
          aria-label="To date"
        />
        <Input
          className="h-9 max-w-xs"
          placeholder={tCommon("search")}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>
      {isLoading ? (
        <div className="space-y-2">
          {Array.from({ length: 3 }).map((_, idx) => (
            <Card key={idx} className="h-16 animate-pulse bg-card p-4" />
          ))}
        </div>
      ) : isError ? (
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {tCommon("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : rows.length === 0 ? (
        <EmptyState title={t("paymentBatchesEmpty")} />
      ) : (
        <div className="space-y-2">
          {rows.map((r) => (
            <Card key={r.id} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <Link
                  href={`/procurement/payment-batches/${r.id}`}
                  className="truncate text-ui font-medium text-primary underline-offset-2 hover:underline"
                >
                  {r.batchNumber}
                </Link>
                <p className="text-caption text-muted-foreground">
                  {r.status} · {r.currency} {r.totalAmount}
                </p>
              </div>
              <div className="flex shrink-0 gap-2">
                {canCreate && r.status === "draft" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => submitMutation.mutate(r)}
                  >
                    {t("submit")}
                  </Button>
                ) : null}
                {canRelease && r.status === "approved" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => releaseMutation.mutate(r)}
                  >
                    {t("release")}
                  </Button>
                ) : null}
                {canCancel && r.status !== "executed" && r.status !== "cancelled" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => { setCancelReason(""); setCancelTarget(r); }}
                  >
                    {t("cancelBatch")}
                  </Button>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}
      {!isLoading && !isError && (data?.totalCount ?? 0) > 0 ? (
        <Pagination
          page={page}
          pageSize={pageSize}
          totalCount={data?.totalCount ?? 0}
          onPageChange={setPage}
          onPageSizeChange={(s) => { setPageSize(s); setPage(1); }}
        />
      ) : null}

      <ConfirmDialog
        open={Boolean(cancelTarget)}
        onOpenChange={(o) => !o && setCancelTarget(null)}
        title={t("cancelBatch")}
        confirmLabel={t("cancelBatch")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={cancelMutation.isPending}
        onConfirm={() => cancelMutation.mutate()}
      >
        <Field label={t("reason")}>
          <Input value={cancelReason} onChange={(e) => setCancelReason(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
