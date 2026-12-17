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
import { getSupplierInvoice, type SupplierInvoiceDetail } from "./api";

export function SupplierInvoiceDetail({ id }: { id: string }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const canView = useCan(PERMISSIONS.SUPPLIER_INVOICE_VIEW);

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
      </Card>
      <Card className="p-4">
        <p className="mb-2 text-ui font-medium">{t("lines")}</p>
        {data.lines.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <div className="space-y-1">
            {data.lines.map((l) => (
              <div key={l.id} className="grid grid-cols-4 gap-2 text-caption">
                <span>#{l.lineNo}</span>
                <span>{l.quantity} × {l.unitPrice}</span>
                <span>{l.matchResult}</span>
                <span>{l.amountVariance}</span>
              </div>
            ))}
          </div>
        )}
      </Card>
    </div>
  );
}
