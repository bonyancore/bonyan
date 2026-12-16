"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  getPaymentBatch,
  executePayment,
  failPayment,
  reversePayment,
  type PaymentBatchDetail,
  type PaymentSummary,
} from "./api";

export function PaymentBatchDetail({ batchId }: { batchId: string }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.PAYMENT_BATCH_VIEW);
  const canExecute = useCan(PERMISSIONS.PAYMENT_BATCH_EXECUTE);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batch", batchId),
    queryFn: ({ signal }) => getPaymentBatch(batchId, signal),
    enabled: Boolean(tenantId && batchId && canView),
    staleTime: 30 * 1000,
  });

  const [actionError, setActionError] = useState<string | null>(null);
  const [executeTarget, setExecuteTarget] = useState<PaymentSummary | null>(null);
  const [executedDate, setExecutedDate] = useState("");
  const [bankReference, setBankReference] = useState("");
  const [reasonTarget, setReasonTarget] = useState<{ payment: PaymentSummary; action: "fail" | "reverse" } | null>(null);
  const [reason, setReason] = useState("");

  const invalidate = () =>
    qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batch", batchId) });

  const executeMutation = useMutation({
    mutationFn: () =>
      executePayment(batchId, executeTarget!.id, executedDate, bankReference || undefined),
    onSuccess: () => {
      invalidate();
      setExecuteTarget(null);
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const failMutation = useMutation({
    mutationFn: () => failPayment(batchId, reasonTarget!.payment.id, reason),
    onSuccess: () => {
      invalidate();
      setReasonTarget(null);
      setReason("");
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reverseMutation = useMutation({
    mutationFn: () => reversePayment(batchId, reasonTarget!.payment.id, reason),
    onSuccess: () => {
      invalidate();
      setReasonTarget(null);
      setReason("");
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  if (!canView) return null;
  if (isLoading) {
    return (
      <div className="space-y-2">
        {Array.from({ length: 3 }).map((_, idx) => (
          <Card key={idx} className="h-16 animate-pulse bg-card p-4" />
        ))}
      </div>
    );
  }
  if (isError) {
    return (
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
    );
  }
  if (!data) return <EmptyState title={t("noData")} />;

  const payments = data.payments ?? [];

  return (
    <div className="space-y-4">
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <Card className="p-4">
        <p className="text-ui font-medium text-foreground">{data.batchNumber}</p>
        <p className="text-caption text-muted-foreground">
          {data.status} · {data.currency} {data.totalAmount}
        </p>
      </Card>
      {payments.length === 0 ? (
        <EmptyState title={t("noPayments")} />
      ) : (
        <div className="space-y-2">
          {payments.map((p) => (
            <Card key={p.id} className="space-y-2 p-4">
              <div className="flex items-center justify-between gap-3">
                <div className="min-w-0 space-y-1">
                  <p className="truncate text-ui font-medium text-foreground">
                    {p.paymentNumber ?? p.id.slice(0, 8)}
                  </p>
                  <p className="text-caption text-muted-foreground">
                    {p.status} · {p.currency} {p.amount}
                  </p>
                </div>
                <div className="flex shrink-0 gap-2">
                  {canExecute && p.status === "Released" ? (
                    <>
                      <Button size="sm" variant="outline" onClick={() => { setExecutedDate(new Date().toISOString().slice(0, 10)); setBankReference(""); setExecuteTarget(p); }}>
                        {t("execute")}
                      </Button>
                      <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ payment: p, action: "fail" }); }}>
                        {t("fail")}
                      </Button>
                    </>
                  ) : null}
                  {canExecute && p.status === "Executed" ? (
                    <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ payment: p, action: "reverse" }); }}>
                      {t("reverse")}
                    </Button>
                  ) : null}
                </div>
              </div>
              {p.allocations && p.allocations.length > 0 ? (
                <ul className="space-y-1 ps-2 text-caption text-muted-foreground">
                  {p.allocations.map((a, idx) => (
                    <li key={idx}>
                      <Link
                        href={`/procurement/supplier-invoices/${a.invoiceId}`}
                        className="text-primary underline-offset-2 hover:underline"
                      >
                        {a.invoiceId.slice(0, 8)}
                      </Link>{" "}
                      · {a.cashAmount}
                    </li>
                  ))}
                </ul>
              ) : null}
            </Card>
          ))}
        </div>
      )}

      <ConfirmDialog
        open={Boolean(executeTarget)}
        onOpenChange={(o) => !o && setExecuteTarget(null)}
        title={t("execute")}
        confirmLabel={t("execute")}
        cancelLabel={tCommon("cancel")}
        loading={executeMutation.isPending}
        onConfirm={() => executeMutation.mutate()}
      >
        <div className="space-y-3">
          <Field label={t("executedDate")}>
            <Input type="date" value={executedDate} onChange={(e) => setExecutedDate(e.target.value)} />
          </Field>
          <Field label={t("bankReference")}>
            <Input value={bankReference} onChange={(e) => setBankReference(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(reasonTarget)}
        onOpenChange={(o) => !o && setReasonTarget(null)}
        title={reasonTarget?.action === "fail" ? t("fail") : t("reverse")}
        confirmLabel={reasonTarget?.action === "fail" ? t("fail") : t("reverse")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={failMutation.isPending || reverseMutation.isPending}
        onConfirm={() => {
          if (reasonTarget?.action === "fail") failMutation.mutate();
          else reverseMutation.mutate();
        }}
      >
        <Field label={t("reason")}>
          <Input value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
