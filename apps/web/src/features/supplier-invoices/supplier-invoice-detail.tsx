"use client";

import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useMutation, useQuery } from "@tanstack/react-query";
import { ActionCard } from "@/components/ui/action-card";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { Button } from "@/components/ui/button";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { useMemo, useState } from "react";
import {
  acceptSupplierInvoiceVariance,
  approveSupplierInvoice,
  cancelSupplierInvoice,
  createSupplierInvoiceCreditNote,
  createSupplierInvoiceDebitNote,
  disputeSupplierInvoice,
  getSupplierInvoice,
  getSupplierInvoiceMatchResult,
  holdSupplierInvoice,
  postSupplierInvoice,
  rejectSupplierInvoice,
  releaseHoldSupplierInvoice,
  rematchSupplierInvoice,
  resolveSupplierInvoiceDispute,
  type SupplierInvoiceDetail,
} from "./api";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
import { ApprovalBar } from "@/features/approvals/approval-bar";
import { RecordHistoryLink } from "@/features/audit/record-history-link";
import { listGoodsReceipts } from "@/features/goods-receipts/api";
import { listPaymentBatches, getPaymentBatch } from "@/features/payment-batches/api";
import { SupplierInvoiceCreateForm } from "./supplier-invoice-create-form";

export function SupplierInvoiceDetail({ id }: { id: string }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const canView = useCan(PERMISSIONS.SUPPLIER_INVOICE_VIEW);
  const canEdit = useCan(PERMISSIONS.SUPPLIER_INVOICE_CREATE);
  const canMatch = useCan(PERMISSIONS.SUPPLIER_INVOICE_MATCH);
  const canApprove = useCan(PERMISSIONS.SUPPLIER_INVOICE_APPROVE);
  const canPost = useCan(PERMISSIONS.SUPPLIER_INVOICE_POST);
  const canHold = useCan(PERMISSIONS.SUPPLIER_INVOICE_HOLD);
  const canDispute = useCan(PERMISSIONS.SUPPLIER_INVOICE_DISPUTE);
  const canReject = useCan(PERMISSIONS.SUPPLIER_INVOICE_REJECT);
  const canAcceptVariance = useCan(PERMISSIONS.SUPPLIER_INVOICE_ACCEPT_VARIANCE);
  const canResolveDispute = useCan(PERMISSIONS.SUPPLIER_INVOICE_RESOLVE_DISPUTE);
  const [editing, setEditing] = useState(false);
  const [varianceOpen, setVarianceOpen] = useState(false);
  const [varianceNote, setVarianceNote] = useState("");
  const [resolveOpen, setResolveOpen] = useState(false);
  const [resolutionNote, setResolutionNote] = useState("");
  const [reasonKind, setReasonKind] = useState<"hold" | "dispute" | "reject" | "cancel" | null>(null);
  const [reasonText, setReasonText] = useState("");
  const [adjustmentKind, setAdjustmentKind] = useState<"credit" | "debit" | null>(null);
  const [adjustmentNo, setAdjustmentNo] = useState("");
  const [adjustmentComment, setAdjustmentComment] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoice", id),
    queryFn: ({ signal }) => getSupplierInvoice(id, signal),
    enabled: Boolean(tenantId && id && canView),
    staleTime: 30 * 1000,
  });

  const matchResultQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoice-match-result", id),
    queryFn: ({ signal }) => getSupplierInvoiceMatchResult(id, signal),
    enabled: Boolean(tenantId && id && canView),
    staleTime: 30 * 1000,
  });

  const acceptVarianceMutation = useMutation({
    mutationFn: () => acceptSupplierInvoiceVariance(id, varianceNote.trim()),
    onSuccess: () => {
      setVarianceOpen(false);
      setVarianceNote("");
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const resolveDisputeMutation = useMutation({
    mutationFn: () => resolveSupplierInvoiceDispute(id, resolutionNote.trim()),
    onSuccess: () => {
      setResolveOpen(false);
      setResolutionNote("");
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rematchMutation = useMutation({
    mutationFn: () => rematchSupplierInvoice(id),
    onSuccess: () => { setActionError(null); void refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const approveMutation = useMutation({
    mutationFn: () => approveSupplierInvoice(id),
    onSuccess: () => { setActionError(null); void refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const postMutation = useMutation({
    mutationFn: () => postSupplierInvoice(id),
    onSuccess: () => { setActionError(null); void refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const releaseHoldMutation = useMutation({
    mutationFn: () => releaseHoldSupplierInvoice(id),
    onSuccess: () => { setActionError(null); void refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reasonMutation = useMutation({
    mutationFn: () => {
      if (reasonKind === "hold") return holdSupplierInvoice(id, reasonText.trim());
      if (reasonKind === "dispute") return disputeSupplierInvoice(id, reasonText.trim());
      if (reasonKind === "reject") return rejectSupplierInvoice(id, reasonText.trim());
      return cancelSupplierInvoice(id, reasonText.trim());
    },
    onSuccess: () => {
      setReasonKind(null);
      setReasonText("");
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const adjustmentMutation = useMutation({
    mutationFn: () => {
      if (!data || !adjustmentKind) throw new Error("Missing invoice");
      const payload = {
        supplierInvoiceNumber: adjustmentNo.trim(),
        invoiceDate: new Date().toISOString().slice(0, 10),
        comment: adjustmentComment.trim() || null,
        withholdingRatePct: 0,
        stampAmount: 0,
        lines: data.lines.map((l) => ({
          purchaseOrderLineId: l.purchaseOrderLineId,
          purchaseOrderLineNo: l.purchaseOrderLineNo,
          description: l.description,
          quantity: l.quantity,
          unitCode: l.unitCode,
          unitPrice: l.unitPrice,
          taxRatePct: l.taxRatePct,
        })),
      };
      return adjustmentKind === "credit"
        ? createSupplierInvoiceCreditNote(id, payload)
        : createSupplierInvoiceDebitNote(id, payload);
    },
    onSuccess: () => {
      setAdjustmentKind(null);
      setAdjustmentNo("");
      setAdjustmentComment("");
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const grListQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", data?.projectId ?? "", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) =>
      listGoodsReceipts({ projectId: data!.projectId, purchaseOrderId: data!.purchaseOrderId, pageSize: 100 }, signal),
    enabled: Boolean(tenantId && data?.projectId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });
  const grRows = useMemo(() => grListQuery.data?.items ?? [], [grListQuery.data]);

  const pbListQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batches", data?.projectId ?? "", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) =>
      listPaymentBatches({ projectId: data!.projectId, purchaseOrderId: data!.purchaseOrderId, pageSize: 100 }, signal),
    enabled: Boolean(tenantId && data?.projectId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });
  const pbRows = useMemo(() => pbListQuery.data?.items ?? [], [pbListQuery.data]);
  const poQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) => getPurchaseOrder(data!.purchaseOrderId, signal),
    enabled: Boolean(tenantId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });
  const pbDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batch-details", data?.purchaseOrderId ?? "", pbRows.map((b) => b.id).join(",")),
    queryFn: ({ signal }) => Promise.all(pbRows.map((b) => getPaymentBatch(b.id, signal))),
    enabled: Boolean(tenantId && pbRows.length > 0),
    staleTime: 30 * 1000,
  });
  const relatedBatches = useMemo(() => {
    const out: { id: string; batchNumber: string }[] = [];
    for (const d of pbDetailQuery.data ?? []) {
      const detail = d;
      const hasInvoice = detail.payments?.some((p) =>
        p.allocations?.some((a) => a.invoiceId === id),
      );
      if (hasInvoice) out.push({ id: detail.id, batchNumber: detail.batchNumber });
    }
    return out;
  }, [pbDetailQuery.data, id]);

  if (!canView) return null;
  if (isLoading) return <div className="space-y-2">{Array.from({ length: 3 }).map((_, i) => <Card key={i} className="h-16 animate-pulse bg-card p-4" />)}</div>;
  if (isError) return <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(error))}</InfoBanner>;
  if (!data) return <EmptyState title={t("noData")} />;

  if (editing) {
    return (
      <SupplierInvoiceCreateForm
        invoiceId={id}
        onDone={() => {
          setEditing(false);
          refetch();
        }}
      />
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap justify-end">
        <RecordHistoryLink entityType="procurement.supplier_invoice" entityId={id} />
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
            href: data.purchaseOrderId ? `/procurement/purchase-orders/${data.purchaseOrderId}` : null,
            recordLabel: poQuery.data?.data?.poNumber ?? data.purchaseOrderId.slice(0, 8),
            status:
              poQuery.data?.data?.status === "issued" || poQuery.data?.data?.status === "closed"
                ? "completed"
                : poQuery.data?.data?.status === "cancelled"
                  ? "blocked"
                  : "in_progress",
          },
          {
            key: "goods-receipt",
            label: "Goods receipt",
            href: grRows[0] ? `/procurement/goods-receipts/${grRows[0].id}` : null,
            recordLabel: grRows.length ? `${grRows.length} GRs` : null,
            status: grRows.length > 0 ? "completed" : "not_created",
          },
          {
            key: "supplier-invoice",
            label: "Supplier invoice",
            href: `/procurement/supplier-invoices/${id}`,
            recordLabel: data.supplierInvoiceNumber,
            status:
              data.status === "posted" || data.status === "approved"
                ? "completed"
                : data.status === "rejected" || data.status === "cancelled" || data.status === "reversed"
                  ? "blocked"
                  : "in_progress",
          },
          {
            key: "payment",
            label: "Payment",
            href: relatedBatches[0] ? `/procurement/payment-batches/${relatedBatches[0].id}` : null,
            recordLabel: relatedBatches.length ? `${relatedBatches.length} batches` : null,
            status: relatedBatches.length > 0 ? "in_progress" : "not_created",
          },
        ]}
      />
      <Card className="space-y-1 p-4">

        <p className="text-ui font-medium text-foreground">
          {data.supplierInvoiceNumber}
          {data.invoiceNumber ? ` (${data.invoiceNumber})` : ""}
        </p>
        <p className="text-caption text-muted-foreground">
          {data.status} · {data.currency} {data.totalAmount}
        </p>
        <div className="grid gap-2 text-caption text-muted-foreground sm:grid-cols-2">
          <span>{t("dueDate")}: {data.dueDate}</span>
          <span>{t("subtotal")}: {data.subtotalAmount}</span>
          <span>{t("tax")}: {data.taxAmount}</span>
          <span>{t("deduction")}: {data.deductionAmount}</span>
          <span>{t("amountPaid")}: {data.amountPaid}</span>
        </div>
        <Link
          href={`/procurement/purchase-orders/${data.purchaseOrderId}`}
          className="text-caption font-medium text-primary underline-offset-2 hover:underline"
        >
          {t("viewPurchaseOrder")}
        </Link>
        {data.disputeReason ? <p className="text-caption text-danger">{data.disputeReason}</p> : null}
        {data.holdReason ? <p className="text-caption text-danger">{data.holdReason}</p> : null}
        {data.approvalInstanceId ? (
          <ApprovalBar instanceId={data.approvalInstanceId} onDecided={() => void refetch()} />
        ) : null}
        <div className="flex flex-wrap gap-2 pt-2">
          {canEdit && (data.status === "draft" || data.status === "requires_review") ? (
            <Button size="sm" variant="outline" onClick={() => setEditing(true)}>
              {tCommon("edit")}
            </Button>
          ) : null}
          {canMatch && (data.status === "draft" || data.status === "requires_review" || data.status === "disputed") ? (
            <Button size="sm" variant="outline" disabled={rematchMutation.isPending} onClick={() => rematchMutation.mutate()}>
              {t("rematch")}
            </Button>
          ) : null}
          {canApprove && data.status === "matched" ? (
            <Button size="sm" disabled={approveMutation.isPending} onClick={() => approveMutation.mutate()}>
              {t("approveForPayment")}
            </Button>
          ) : null}
          {canPost && data.status === "approved" ? (
            <Button size="sm" disabled={postMutation.isPending} onClick={() => postMutation.mutate()}>
              {t("postInvoice")}
            </Button>
          ) : null}
          {canHold && (data.status === "requires_review" || data.status === "matched") ? (
            <Button size="sm" variant="outline" onClick={() => { setReasonText(""); setReasonKind("hold"); }}>
              {t("hold")}
            </Button>
          ) : null}
          {canHold && data.status === "on_hold" ? (
            <Button size="sm" variant="outline" disabled={releaseHoldMutation.isPending} onClick={() => releaseHoldMutation.mutate()}>
              {t("releaseHold")}
            </Button>
          ) : null}
          {canDispute && ["requires_review", "matched", "approved", "posted"].includes(data.status) ? (
            <Button size="sm" variant="outline" onClick={() => { setReasonText(""); setReasonKind("dispute"); }}>
              {t("dispute")}
            </Button>
          ) : null}
          {canAcceptVariance && data.status === "requires_review" ? (
            <Button size="sm" variant="outline" onClick={() => setVarianceOpen(true)}>
              {t("acceptVariance")}
            </Button>
          ) : null}
          {canResolveDispute && data.status === "disputed" ? (
            <Button size="sm" variant="outline" onClick={() => setResolveOpen(true)}>
              {t("resolveDispute")}
            </Button>
          ) : null}
          {canReject && ["draft", "requires_review", "disputed", "on_hold"].includes(data.status) ? (
            <Button size="sm" variant="outline" onClick={() => { setReasonText(""); setReasonKind("reject"); }}>
              {t("reject")}
            </Button>
          ) : null}
          {canReject && ["draft", "requires_review", "matched", "disputed", "on_hold", "approved"].includes(data.status) ? (
            <Button size="sm" variant="ghost" onClick={() => { setReasonText(""); setReasonKind("cancel"); }}>
              {tCommon("cancel")}
            </Button>
          ) : null}
          {canEdit && (data.status === "posted" || data.status === "approved") ? (
            <>
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setAdjustmentNo("");
                  setAdjustmentComment("");
                  setAdjustmentKind("credit");
                }}
              >
                {t("creditNote")}
              </Button>
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setAdjustmentNo("");
                  setAdjustmentComment("");
                  setAdjustmentKind("debit");
                }}
              >
                {t("debitNote")}
              </Button>
            </>
          ) : null}
        </div>
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      </Card>
      <div className="grid gap-3 md:grid-cols-3">
        <ActionCard
          chipTone="warn"
          chipLabel={t("acceptVariance")}
          title={t("actionAcceptTitle")}
          description={t("actionAcceptBody")}
          action={
            canAcceptVariance && data.status === "requires_review" ? (
              <Button size="sm" variant="outline" onClick={() => setVarianceOpen(true)}>
                {t("acceptVariance")}
              </Button>
            ) : undefined
          }
        />
        <ActionCard
          chipTone="info"
          chipLabel={t("creditNote")}
          title={t("actionCreditTitle")}
          description={t("actionCreditBody")}
          action={
            canEdit && (data.status === "posted" || data.status === "approved") ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setAdjustmentNo("");
                  setAdjustmentComment("");
                  setAdjustmentKind("credit");
                }}
              >
                {t("creditNote")}
              </Button>
            ) : undefined
          }
        />
        <ActionCard
          chipTone="danger"
          chipLabel={t("resolveDispute")}
          title={t("actionDisputeTitle")}
          description={t("actionDisputeBody")}
          action={
            canResolveDispute && data.status === "disputed" ? (
              <Button size="sm" variant="outline" onClick={() => setResolveOpen(true)}>
                {t("resolveDispute")}
              </Button>
            ) : undefined
          }
        />
      </div>

      <Card className="p-4">
        <div className="mb-2 flex items-center justify-between gap-2">
          <p className="text-ui font-medium">{t("lines")}</p>
          {matchResultQuery.data ? (
            <span className="num text-caption text-muted-foreground">
              {matchResultQuery.data.length}
            </span>
          ) : null}
        </div>
        {(matchResultQuery.data?.length ? matchResultQuery.data : data.lines).length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <div className="space-y-2">
            {(matchResultQuery.data?.length ? matchResultQuery.data : data.lines).map((l) => {
              const matched = l.matchResult === "matched" || l.matchResult === "auto_matched";
              const varianceTone =
                l.amountVariance === 0
                  ? "text-ok-800"
                  : Math.abs(l.amountVariance) > 0.01
                    ? "text-danger-900"
                    : "text-muted-foreground";
              return (
                <div
                  key={l.id}
                  className="grid grid-cols-2 gap-x-3 gap-y-1 rounded-md border border-border p-2 text-caption sm:grid-cols-4"
                >
                  <span className="font-medium text-foreground">#{l.lineNo}</span>
                  <span className="text-muted-foreground">
                    {l.quantity} × {l.unitPrice}
                  </span>
                  <StatusChip tone={matched ? "ok" : "warn"}>{l.matchResult}</StatusChip>
                  <span className={varianceTone}>
                    {t("variance")}: {l.amountVariance}
                    {l.priceVariancePct !== null ? ` (${l.priceVariancePct}%)` : ""}
                  </span>
                  {l.quantityVariance !== 0 ? (
                    <span className="col-span-2 text-muted-foreground sm:col-span-4">
                      {t("qtyVariance")}: {l.quantityVariance} · {t("matchable")}: {l.matchableQuantity}
                    </span>
                  ) : null}
                </div>
              );
            })}
          </div>
        )}
      </Card>
      {(grRows.length ?? 0) > 0 ? (
        <Card className="p-4">
          <p className="mb-2 text-ui font-medium">{t("linkedGoodsReceipts")}</p>
          <div className="space-y-1">
            {grRows.map((gr) => (
              <div key={gr.id} className="flex flex-wrap items-center justify-between gap-2 text-caption">
                <Link
                  href={`/procurement/goods-receipts/${gr.id}`}
                  className="font-medium text-primary underline-offset-2 hover:underline"
                >
                  {gr.grnNumber ?? gr.id.slice(0, 8)}
                </Link>
                <span className="text-muted-foreground">{gr.status}</span>
              </div>
            ))}
          </div>
        </Card>
      ) : null}
      {relatedBatches.length > 0 ? (
        <Card className="p-4">
          <p className="mb-2 text-ui font-medium">{t("paymentBatches")}</p>
          <div className="space-y-1">
            {relatedBatches.map((b) => (
              <div key={b.id} className="flex flex-wrap items-center justify-between gap-2 text-caption">
                <Link
                  href={`/procurement/payment-batches/${b.id}`}
                  className="font-medium text-primary underline-offset-2 hover:underline"
                >
                  {b.batchNumber}
                </Link>
              </div>
            ))}
          </div>
        </Card>
      ) : null}

      <ConfirmDialog
        open={varianceOpen}
        onOpenChange={setVarianceOpen}
        title={t("acceptVarianceTitle")}
        confirmLabel={t("acceptVariance")}
        cancelLabel={tCommon("cancel")}
        loading={acceptVarianceMutation.isPending}
        disabled={!varianceNote.trim()}
        onConfirm={() => acceptVarianceMutation.mutate()}
      >
        <Field id="variance-note" label={t("reviewNote")} required>
          <Textarea id="variance-note" value={varianceNote} onChange={(e) => setVarianceNote(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={resolveOpen}
        onOpenChange={setResolveOpen}
        title={t("resolveDisputeTitle")}
        confirmLabel={t("resolveDispute")}
        cancelLabel={tCommon("cancel")}
        loading={resolveDisputeMutation.isPending}
        disabled={!resolutionNote.trim()}
        onConfirm={() => resolveDisputeMutation.mutate()}
      >
        <Field id="resolution-note" label={t("resolutionNote")} required>
          <Textarea id="resolution-note" value={resolutionNote} onChange={(e) => setResolutionNote(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(reasonKind)}
        onOpenChange={(open) => !open && setReasonKind(null)}
        title={reasonKind === "hold" ? t("hold") : reasonKind === "dispute" ? t("dispute") : reasonKind === "reject" ? t("reject") : tCommon("cancel")}
        confirmLabel={reasonKind === "hold" ? t("hold") : reasonKind === "dispute" ? t("dispute") : reasonKind === "reject" ? t("reject") : tCommon("cancel")}
        cancelLabel={tCommon("cancel")}
        loading={reasonMutation.isPending}
        disabled={!reasonText.trim()}
        onConfirm={() => reasonMutation.mutate()}
      >
        <Field id="si-reason" label={t("reason")} required>
          <Textarea id="si-reason" value={reasonText} onChange={(e) => setReasonText(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(adjustmentKind)}
        onOpenChange={(open) => !open && setAdjustmentKind(null)}
        title={adjustmentKind === "credit" ? t("creditNoteTitle") : t("debitNoteTitle")}
        confirmLabel={adjustmentKind === "credit" ? t("creditNote") : t("debitNote")}
        cancelLabel={tCommon("cancel")}
        loading={adjustmentMutation.isPending}
        disabled={!adjustmentNo.trim()}
        onConfirm={() => adjustmentMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="adj-number" label={t("adjustmentNumber")} required>
            <Input
              id="adj-number"
              dir="ltr"
              value={adjustmentNo}
              onChange={(e) => setAdjustmentNo(e.target.value)}
            />
          </Field>
          <Field id="adj-comment" label={t("reviewNote")}>
            <Textarea
              id="adj-comment"
              value={adjustmentComment}
              onChange={(e) => setAdjustmentComment(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>
    </div>
  );
}
