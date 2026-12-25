"use client";

import { useMemo, useState } from "react";
import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useQuery } from "@tanstack/react-query";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { listSuppliers } from "@/features/purchase-orders/api";
import { listGoodsReceipts } from "./api";
import { listSupplierInvoices } from "@/features/supplier-invoices/api";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { getFileDownloadUrl } from "@/lib/api/files";
import { getGoodsReceipt, type GoodsReceiptDetail } from "./api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";

export function GoodsReceiptDetail({ id }: { id: string }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const canView = useCan(PERMISSIONS.GOODS_RECEIPT_VIEW);
  const canViewFiles = useCan(PERMISSIONS.FILE_VIEW);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipt", id),
    queryFn: ({ signal }) => getGoodsReceipt(id, signal),
    enabled: Boolean(tenantId && id && canView),
    staleTime: 30 * 1000,
  });

  const poQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) => getPurchaseOrder(data!.purchaseOrderId, signal),
    enabled: Boolean(tenantId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });
  const suppliersQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers"),
    queryFn: ({ signal }) => listSuppliers(undefined, undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 60 * 1000,
  });

  const grListQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", data?.projectId ?? "", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) =>
      listGoodsReceipts({ projectId: data!.projectId, purchaseOrderId: data!.purchaseOrderId, pageSize: 100 }, signal),
    enabled: Boolean(tenantId && data?.projectId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });
  const grRows = useMemo(() => grListQuery.data?.items ?? [], [grListQuery.data]);
  const grAllDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipt-all-details", data?.purchaseOrderId ?? "", grRows.map((g) => g.id).join(",")),
    queryFn: ({ signal }) => Promise.all(grRows.map((g) => getGoodsReceipt(g.id, signal))),
    enabled: Boolean(tenantId && grRows.length > 0),
    staleTime: 30 * 1000,
  });
  const remainingByLine = useMemo(() => {
    const acceptedMap = new Map<string, number>();
    for (const d of grAllDetailQuery.data ?? []) {
      for (const l of d.lines ?? []) {
        acceptedMap.set(l.purchaseOrderLineId, (acceptedMap.get(l.purchaseOrderLineId) ?? 0) + (l.acceptedQty ?? 0));
      }
    }
    const po = poQuery.data?.data;
    const currentVer =
      po?.versions?.find((v: { versionNo: number }) => v.versionNo === po.currentVersionNo) ??
      po?.versions?.[po.versions.length - 1];
    const map = new Map<string, number>();
    for (const line of currentVer?.lines ?? []) {
      const accepted = acceptedMap.get(line.id) ?? 0;
      map.set(line.id, Math.max(0, (line.quantity ?? 0) - accepted));
    }
    return map;
  }, [grAllDetailQuery.data, poQuery.data]);

  const invoicesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoices", data?.projectId ?? "", data?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) => listSupplierInvoices({ projectId: data!.projectId, purchaseOrderId: data!.purchaseOrderId, pageSize: 100 }, signal),
    enabled: Boolean(tenantId && data?.projectId && data?.purchaseOrderId),
    staleTime: 30 * 1000,
  });

  if (!canView) return null;
  if (isLoading) return <div className="space-y-2">{Array.from({ length: 3 }).map((_, i) => <Card key={i} className="h-16 animate-pulse bg-card p-4" />)}</div>;
  if (isError) return <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(error))}</InfoBanner>;
  if (!data) return <EmptyState title={t("noData")} />;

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
            href: `/procurement/goods-receipts/${id}`,
            recordLabel: data.grnNumber ?? id.slice(0, 8),
            status: data.status === "Posted" ? "completed" : data.status === "Reversed" ? "blocked" : "in_progress",
          },
          {
            key: "supplier-invoice",
            label: "Supplier invoice",
            href: invoicesQuery.data?.items?.[0] ? `/procurement/supplier-invoices/${invoicesQuery.data.items[0].id}` : null,
            recordLabel: invoicesQuery.data?.items?.length
              ? `${invoicesQuery.data.items.length} invoices`
              : null,
            status: (invoicesQuery.data?.items?.length ?? 0) > 0 ? "in_progress" : "not_created",
          },
          { key: "payment", label: "Payment", status: "not_created" },
        ]}
      />
      <Card className="space-y-1 p-4">

        <p className="text-ui font-medium text-foreground">{data.grnNumber ?? data.id.slice(0, 8)}</p>
        <p className="text-caption text-muted-foreground">{data.status} · {data.receiptDate}</p>
        {poQuery.data?.data ? (
          <p className="text-caption text-muted-foreground">
            {t("purchaseOrder")}: {poQuery.data.data.poNumber}
          </p>
        ) : null}
        {(() => {
          const supplier = suppliersQuery.data?.data?.find((s) => s.partyId === poQuery.data?.data?.supplierId);
          const name = supplier?.nameEn ?? supplier?.nameAr;
          return name ? <p className="text-caption text-muted-foreground">{t("supplier")}: {name}</p> : null;
        })()}
        <Link
          href={`/procurement/purchase-orders/${data.purchaseOrderId}`}
          className="text-caption font-medium text-primary underline-offset-2 hover:underline"
        >
          {t("viewPurchaseOrder")}
        </Link>
        {data.reversalReason ? <p className="text-caption text-danger">{data.reversalReason}</p> : null}
      </Card>
      <Card className="p-4">
        <p className="mb-2 text-ui font-medium">{t("lines")}</p>
        {data.lines.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <div className="space-y-1">
            {data.lines.map((l) => (
              <div key={l.id} className="space-y-1 rounded-md border border-border p-2 text-caption">
                <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                  <span>#{l.lineNo}</span>
                  <span>{l.deliveredQty}/{l.acceptedQty}/{l.rejectedQty}</span>
                  <span>{l.unitCode}</span>
                  <span>{l.condition}</span>
                </div>
                <p className="text-muted-foreground">
                  {t("toleranceDecision")}: {l.toleranceDecision}
                  {l.rejectionReason ? ` · ${l.rejectionReason}` : ""}
                </p>
                {l.deliveredQty !== l.acceptedQty + l.rejectedQty ? (
                  <p className="text-danger">
                    {t("discrepancy")}: {l.deliveredQty - (l.acceptedQty + l.rejectedQty)}
                  </p>
                ) : null}
                <p className="text-muted-foreground">
                  {t("remainingPoQuantity")}: {remainingByLine.get(l.purchaseOrderLineId) ?? "—"}
                </p>
              </div>
            ))}
          </div>
        )}
      </Card>
      {(invoicesQuery.data?.items?.length ?? 0) > 0 ? (
        <Card className="p-4">
          <p className="mb-2 text-ui font-medium">{t("downstreamInvoices")}</p>
          <div className="space-y-1">
            {invoicesQuery.data!.items.map((inv) => (
              <div key={inv.id} className="flex flex-wrap items-center justify-between gap-2 text-caption">
                <Link
                  href={`/procurement/supplier-invoices/${inv.id}`}
                  className="font-medium text-primary underline-offset-2 hover:underline"
                >
                  {inv.supplierInvoiceNumber}
                </Link>
                <span className="text-muted-foreground">{inv.status}</span>
              </div>
            ))}
          </div>
        </Card>
      ) : null}
      <Card className="p-4">
        <p className="mb-2 text-ui font-medium">{t("attachments")}</p>
        {downloadError ? <InfoBanner tone="danger">{downloadError}</InfoBanner> : null}
        {data.attachments.length === 0 ? (
          <EmptyState title={t("noAttachments")} />
        ) : (
          <div className="space-y-2">
            {data.attachments.map((att) => (
              <div key={att.id} className="flex flex-wrap items-center justify-between gap-2 text-caption">
                <span>
                  {att.kind}
                  {att.takenAt ? ` · ${att.takenAt}` : ""}
                </span>
                {canViewFiles ? (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={async () => {
                      setDownloadError(null);
                      try {
                        const res = await getFileDownloadUrl(att.fileId);
                        window.open(res.url, "_blank", "noopener,noreferrer");
                      } catch (err) {
                        setDownloadError(tErrors(resolveErrorKey(err)));
                      }
                    }}
                  >
                    {t("downloadEvidence")}
                  </Button>
                ) : null}
              </div>
            ))}
          </div>
        )}
      </Card>
    </div>
  );
}
