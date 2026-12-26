"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
import { RecordHistoryLink } from "@/features/audit/record-history-link";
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
import { formatDateValue } from "@/lib/format";
import {
  downloadPaymentBatchBankFile,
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
  const locale = useLocale();
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.PAYMENT_BATCH_VIEW);
  const canExecute = useCan(PERMISSIONS.PAYMENT_BATCH_EXECUTE);
  const canRelease = useCan(PERMISSIONS.PAYMENT_BATCH_RELEASE);
  const [bankFileLoading, setBankFileLoading] = useState(false);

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

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batch", batchId) });
    qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "supplier-invoices") });
  };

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

  const payments = data?.payments ?? [];
  const firstPoId = payments.flatMap((p) => p.allocations).find((a) => a.purchaseOrderId)?.purchaseOrderId ?? null;
  const firstInvoiceId = payments.flatMap((p) => p.allocations).find((a) => a.invoiceId)?.invoiceId ?? null;
  const poQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-po", firstPoId ?? ""),
    queryFn: ({ signal }) => getPurchaseOrder(firstPoId!, signal),
    enabled: Boolean(tenantId && firstPoId),
    staleTime: 30 * 1000,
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

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap justify-end">
        <RecordHistoryLink entityType="procurement.payment_batch" entityId={batchId} />
      </div>
      <ProcurementJourney
        stages={[
          {
            key: "purchase-request",
            label: "Purchase request",
            href: poQuery.data?.data?.sourcePurchaseRequestId
              ? `/procurement/purchase-requests/${poQuery.data.data.sourcePurchaseRequestId}`
              : null,
            recordLabel: poQuery.data?.data?.sourcePurchaseRequestId?.slice(0, 8) ?? null,
            status: poQuery.data?.data?.sourcePurchaseRequestId ? "completed" : "not_created",
          },
          {
            key: "rfq",
            label: "RFQ",
            href: poQuery.data?.data?.sourceRfqId ? `/procurement/rfqs/${poQuery.data.data.sourceRfqId}` : null,
            recordLabel: poQuery.data?.data?.sourceRfqId?.slice(0, 8) ?? null,
            status: poQuery.data?.data?.sourceRfqId ? "completed" : "not_created",
          },
          {
            key: "purchase-order",
            label: "Purchase order",
            href: firstPoId ? `/procurement/purchase-orders/${firstPoId}` : null,
            recordLabel: firstPoId?.slice(0, 8) ?? null,
            status: firstPoId ? "completed" : "not_created",
          },
          {
            key: "goods-receipt",
            label: "Goods receipt",
            status: "not_created",
          },
          {
            key: "supplier-invoice",
            label: "Supplier invoice",
            href: firstInvoiceId ? `/procurement/supplier-invoices/${firstInvoiceId}` : null,
            recordLabel: firstInvoiceId?.slice(0, 8) ?? null,
            status: firstInvoiceId ? "completed" : "not_created",
          },
          {
            key: "payment",
            label: "Payment",
            href: `/procurement/payment-batches/${batchId}`,
            recordLabel: data.batchNumber,
            status:
              data.status === "executed" ? "completed" : data.status === "cancelled" ? "blocked" : "in_progress",
          },
        ]}
      />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <Card className="space-y-2 p-4">
        <p className="text-ui font-medium text-foreground">{data.batchNumber}</p>
        <p className="text-caption text-muted-foreground">
          {data.status} · {data.currency} {data.totalAmount}
        </p>
        {data.approvalInstanceId ? (
          <Link
            href={`/system/approvals/instances/${data.approvalInstanceId}`}
            className="text-caption font-medium text-primary underline-offset-2 hover:underline"
          >
            {t("viewApproval")}
          </Link>
        ) : null}
        {data.submittedAt ? <p className="text-caption text-muted-foreground">{t("submittedAt")}: {formatDateValue(data.submittedAt, { locale, numerals })}</p> : null}
        {data.approvedAt ? <p className="text-caption text-muted-foreground">{t("approvedAt")}: {formatDateValue(data.approvedAt, { locale, numerals })}</p> : null}
        {data.releasedAt ? <p className="text-caption text-muted-foreground">{t("releasedAt")}: {formatDateValue(data.releasedAt, { locale, numerals })}</p> : null}
        {data.cancelReason ? <p className="text-caption text-danger">{data.cancelReason}</p> : null}
        {canRelease &&
        ["approved", "released", "executed"].includes(data.status.toLowerCase()) ? (
          <div className="pt-2">
            <Button
              size="sm"
              variant="outline"
              disabled={bankFileLoading}
              onClick={async () => {
                setBankFileLoading(true);
                setActionError(null);
                try {
                  const { blob, fileName } = await downloadPaymentBatchBankFile(batchId);
                  const url = URL.createObjectURL(blob);
                  const anchor = document.createElement("a");
                  anchor.href = url;
                  anchor.download = fileName ?? `${data.batchNumber}-bank-file.csv`;
                  document.body.appendChild(anchor);
                  anchor.click();
                  anchor.remove();
                  URL.revokeObjectURL(url);
                } catch (err) {
                  setActionError(tErrors(resolveErrorKey(err)));
                } finally {
                  setBankFileLoading(false);
                }
              }}
            >
              {bankFileLoading ? t("exportingBankFile") : t("exportBankFile")}
            </Button>
          </div>
        ) : null}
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
                  {p.scheduledDate ? <p className="text-caption text-muted-foreground">{t("scheduledDate")}: {p.scheduledDate}</p> : null}
                  {p.bankName || p.maskedIban ? <p className="text-caption text-muted-foreground">{[p.bankName, p.accountName, p.maskedIban].filter(Boolean).join(" · ")}</p> : null}
                  {p.bankReference ? <p className="text-caption text-muted-foreground">{t("bankReference")}: {p.bankReference}</p> : null}
                  {p.executedDate ? <p className="text-caption text-muted-foreground">{t("executedDate")}: {p.executedDate}</p> : null}
                  {p.failureReason ? <p className="text-caption text-danger">{p.failureReason}</p> : null}
                  {p.reversalReason ? <p className="text-caption text-danger">{p.reversalReason}</p> : null}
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
                        {t("invoiceShort")} {a.invoiceId.slice(0, 8)}
                      </Link>
                      {a.purchaseOrderId ? (
                        <>
                          {" · "}
                          <Link
                            href={`/procurement/purchase-orders/${a.purchaseOrderId}`}
                            className="text-primary underline-offset-2 hover:underline"
                          >
                            {t("poShort")} {a.purchaseOrderId.slice(0, 8)}
                          </Link>
                        </>
                      ) : null}
                      {" · "}{a.cashAmount}
                      {a.paidExVatAmount ? ` · ex-VAT ${a.paidExVatAmount}` : ""}
                      {a.settledFraction ? ` · ${(a.settledFraction * 100).toFixed(0)}%` : ""}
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
