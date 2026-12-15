"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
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

export function PaymentBatchesList() {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.PAYMENT_BATCH_VIEW);
  const canCreate = useCan(PERMISSIONS.PAYMENT_BATCH_CREATE);
  const canSubmit = useCan(PERMISSIONS.PAYMENT_BATCH_CREATE);
  const canRelease = useCan(PERMISSIONS.PAYMENT_BATCH_RELEASE);
  const canCancel = useCan(PERMISSIONS.PAYMENT_BATCH_CANCEL);

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [cancelTarget, setCancelTarget] = useState<PaymentBatchSummary | null>(null);
  const [cancelReason, setCancelReason] = useState("");

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId),
    queryFn: ({ signal }) =>
      listPaymentBatches({ projectId: activeProjectId! }, signal),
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

  const rows: PaymentBatchSummary[] = data?.items ?? [];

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
                {canSubmit && r.status === "Draft" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => submitMutation.mutate(r)}
                  >
                    {t("submit")}
                  </Button>
                ) : null}
                {canRelease && r.status === "Approved" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => releaseMutation.mutate(r)}
                  >
                    {t("release")}
                  </Button>
                ) : null}
                {canCancel && r.status !== "Executed" && r.status !== "Cancelled" ? (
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
