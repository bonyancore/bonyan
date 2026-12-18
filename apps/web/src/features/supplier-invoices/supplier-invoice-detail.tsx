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
import { useState } from "react";
import { getSupplierInvoice, type SupplierInvoiceDetail } from "./api";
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
      <Card className="space-y-1 p-4">
        <p className="text-ui font-medium text-foreground">
          {data.supplierInvoiceNumber}
          {data.invoiceNumber ? ` (${data.invoiceNumber})` : ""}
        </p>
        <p className="text-caption text-muted-foreground">
          {data.status} · {data.currency} {data.totalAmount}
        </p>
        <Link
          href={`/procurement/purchase-orders/${data.purchaseOrderId}`}
          className="text-caption font-medium text-primary underline-offset-2 hover:underline"
        >
          {t("viewPurchaseOrder")}
        </Link>
        {data.disputeReason ? <p className="text-caption text-danger">{data.disputeReason}</p> : null}
        {data.holdReason ? <p className="text-caption text-danger">{data.holdReason}</p> : null}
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
    </div>
  );
}
