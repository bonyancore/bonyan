"use client";

import { useMemo } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { ArrowLeft } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "./procurement-nav";
import { useAuthStore } from "@/features/auth/store";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { formatCurrency } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { getPurchaseOrder, type PurchaseOrder } from "../api";
import { listGoodsReceipts, getGoodsReceipt } from "@/features/goods-receipts/api";
import { listSupplierInvoices, getSupplierInvoice } from "@/features/supplier-invoices/api";
import { listPaymentBatches, getPaymentBatch } from "@/features/payment-batches/api";
import { currentVersion } from "../model";

export function PurchaseOrderReconciliation({ orderId }: { orderId: string }) {
  const t = useTranslations("purchaseOrders");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const router = useRouter();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();

  const poQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", orderId),
    queryFn: ({ signal }) => getPurchaseOrder(orderId, signal),
    enabled: Boolean(tenantId && orderId),
    staleTime: 30 * 1000,
  });

  const order = (poQuery.data as { data?: PurchaseOrder } | undefined)?.data;
  const projectId = order?.projectId ?? activeProjectId ?? "";

  const grQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", projectId, "po", orderId),
    queryFn: ({ signal }) => listGoodsReceipts({ projectId, purchaseOrderId: orderId }, signal),
    enabled: Boolean(tenantId && projectId && orderId),
    staleTime: 30 * 1000,
  });

  const siQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoices", projectId, "po", orderId),
    queryFn: ({ signal }) => listSupplierInvoices({ projectId, purchaseOrderId: orderId }, signal),
    enabled: Boolean(tenantId && projectId && orderId),
    staleTime: 30 * 1000,
  });

  const pbQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batches", projectId),
    queryFn: ({ signal }) => listPaymentBatches({ projectId }, signal),
    enabled: Boolean(tenantId && projectId),
    staleTime: 30 * 1000,
  });

  const ver = order ? currentVersion(order) : undefined;
  const currency = ver?.currency ?? "";

  const grRows = useMemo(() => grQuery.data?.items ?? [], [grQuery.data]);
  const siRows = useMemo(() => siQuery.data?.items ?? [], [siQuery.data]);
  const pbRows = useMemo(() => pbQuery.data?.items ?? [], [pbQuery.data]);

  const grDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipt-details", orderId, grRows.map((g) => g.id).join(",")),
    queryFn: ({ signal }) => Promise.all(grRows.map((g) => getGoodsReceipt(g.id, signal))),
    enabled: Boolean(tenantId && grRows.length > 0),
    staleTime: 30 * 1000,
  });
  const grDetailRows = useMemo(() => grDetailQuery.data ?? [], [grDetailQuery.data]);

  const siDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoice-details", orderId, siRows.map((i) => i.id).join(",")),
    queryFn: ({ signal }) => Promise.all(siRows.map((i) => getSupplierInvoice(i.id, signal))),
    enabled: Boolean(tenantId && siRows.length > 0),
    staleTime: 30 * 1000,
  });
  const siDetailRows = useMemo(() => siDetailQuery.data ?? [], [siDetailQuery.data]);

  const pbDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "payment-batch-details", orderId, pbRows.map((b) => b.id).join(",")),
    queryFn: ({ signal }) => Promise.all(pbRows.map((b) => getPaymentBatch(b.id, signal))),
    enabled: Boolean(tenantId && pbRows.length > 0),
    staleTime: 30 * 1000,
  });
  const pbDetailRows = useMemo(() => pbDetailQuery.data ?? [], [pbDetailQuery.data]);

  const invoiceIds = useMemo(() => new Set(siRows.map((i) => i.id)), [siRows]);

  const receivedByLine = useMemo(() => {
    const map = new Map<string, number>();
    for (const d of grDetailRows) {
      for (const l of d?.lines ?? []) {
        const key = l.purchaseOrderLineId;
        map.set(key, (map.get(key) ?? 0) + (l.acceptedQty ?? 0));
      }
    }
    return map;
  }, [grDetailRows]);

  const invoicedByLine = useMemo(() => {
    const map = new Map<string, number>();
    for (const d of siDetailRows) {
      for (const l of d?.lines ?? []) {
        const key = l.purchaseOrderLineId;
        map.set(key, (map.get(key) ?? 0) + (l.quantity ?? 0));
      }
    }
    return map;
  }, [siDetailRows]);

  const invoicedTotal = useMemo(() => siRows.reduce((s: number, i) => s + (i.totalAmount ?? 0), 0), [siRows]);

  const paidTotal = useMemo(() => {
    let total = 0;
    for (const d of pbDetailRows) {
      for (const p of d?.payments ?? []) {
        for (const a of p.allocations ?? []) {
          if (invoiceIds.has(a.invoiceId)) total += a.cashAmount ?? 0;
        }
      }
    }
    return total;
  }, [pbDetailRows, invoiceIds]);

  // payment batches list returns summary without payments/allocations. So paidTotal will be 0 from summary.
  // Need detail fetch for allocations. We'll fetch details for each batch.

  if (poQuery.isLoading) {
    return (
      <>
        <ProcurementNav />
        <div className="space-y-2" role="status">
          <Card className="h-20 animate-pulse" />
          <Card className="h-40 animate-pulse" />
        </div>
      </>
    );
  }

  if (poQuery.isError || !order) {
    return (
      <>
        <ProcurementNav />
        <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => poQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(poQuery.error))}</InfoBanner>
      </>
    );
  }

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={`${t("reconciliationTitle")} · ${order.poNumber}`}
        subtitle={t("reconciliationSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title"), href: "/procurement/purchase-orders" },
          { label: order.poNumber, href: `/procurement/purchase-orders/${orderId}` },
          { label: t("reconciliationTitle") },
        ]}
        actions={
          <Button variant="ghost" onClick={() => router.push(`/procurement/purchase-orders/${orderId}`)}>
            <ArrowLeft className="h-4 w-4 rtl:rotate-180" />
            {t("backToList")}
          </Button>
        }
      />

      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        <Card className="p-4">
          <Overline>{t("committed")}</Overline>
          <p className="num text-h2 font-semibold text-foreground">
            {ver ? formatCurrency(ver.totalAmount, currency, { locale }) : "—"}
          </p>
        </Card>
        <Card className="p-4">
          <Overline>{t("received")}</Overline>
          <p className="text-caption text-muted-foreground">
            {grRows.length} receipt(s)
          </p>
        </Card>
        <Card className="p-4">
          <Overline>{t("invoiced")}</Overline>
          <p className="num text-h2 font-semibold text-foreground">
            {formatCurrency(invoicedTotal, currency, { locale })}
          </p>
        </Card>
        <Card className="p-4">
          <Overline>{t("paid")}</Overline>
          <p className="num text-h2 font-semibold text-foreground">
            {formatCurrency(paidTotal, currency, { locale })}
          </p>
        </Card>
      </div>

      <Card className="space-y-3 p-5">
        <h2 className="text-h2 text-foreground">{t("lines")}</h2>
        {ver ? (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[640px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="px-3 py-2 text-start font-medium">{t("lineNo")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("description")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("ordered")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("received")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("invoiced")}</th>
                </tr>
              </thead>
              <tbody>
                {ver.lines.map((line) => (
                  <tr key={line.id} className="border-b border-border last:border-0">
                    <td className="px-3 py-2"><span className="num">{line.lineNo}</span></td>
                    <td className="px-3 py-2">{line.description}</td>
                    <td className="px-3 py-2"><span className="num">{line.quantity} {line.unitCode}</span></td>
                    <td className="px-3 py-2"><span className="num">{receivedByLine.get(line.id) ?? 0}</span></td>
                    <td className="px-3 py-2"><span className="num">{invoicedByLine.get(line.id) ?? 0}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          <EmptyState title={t("noData")} />
        )}
      </Card>

      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("goodsReceipts")}</h2>
        {grRows.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <ul className="space-y-1 text-caption text-muted-foreground">
            {grRows.map((g) => (
              <li key={g.id}>
                {g.grnNumber ?? g.id.slice(0, 8)} · {g.status} · {g.receiptDate} · accepted: {g.acceptedCount ?? "—"}
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("supplierInvoices")}</h2>
        {siRows.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <ul className="space-y-1 text-caption text-muted-foreground">
            {siRows.map((i) => (
              <li key={i.id}>
                {i.supplierInvoiceNumber} · {i.status} · {i.currency} {i.totalAmount}
              </li>
            ))}
          </ul>
        )}
      </Card>
    </>
  );
}