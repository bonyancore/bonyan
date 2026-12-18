"use client";

import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useQuery } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { useMemo, useState } from "react";
import { getSupplierInvoice, type SupplierInvoiceDetail } from "./api";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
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
  const [editing, setEditing] = useState(false);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoice", id),
    queryFn: ({ signal }) => getSupplierInvoice(id, signal),
    enabled: Boolean(tenantId && id && canView),
    staleTime: 30 * 1000,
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
          <Link
            href={`/system/approvals/instances/${data.approvalInstanceId}`}
            className="text-caption font-medium text-primary underline-offset-2 hover:underline"
          >
            {t("viewApproval")}
          </Link>
        ) : null}
        {canEdit && (data.status === "draft" || data.status === "match_exception") ? (
          <Button size="sm" variant="outline" onClick={() => setEditing(true)}>
            {tCommon("edit")}
          </Button>
        ) : null}
      </Card>
      <Card className="p-4">
        <p className="mb-2 text-ui font-medium">{t("lines")}</p>
        {data.lines.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <div className="space-y-2">
            {data.lines.map((l) => {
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
                  <span className={matched ? "text-ok-800" : "text-warn-900"}>{l.matchResult}</span>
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
    </div>
  );
}
