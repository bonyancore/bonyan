"use client";

import { useState } from "react";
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
import { getFileDownloadUrl } from "@/lib/api/files";
import { getGoodsReceipt, type GoodsReceiptDetail } from "./api";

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

  if (!canView) return null;
  if (isLoading) return <div className="space-y-2">{Array.from({ length: 3 }).map((_, i) => <Card key={i} className="h-16 animate-pulse bg-card p-4" />)}</div>;
  if (isError) return <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(error))}</InfoBanner>;
  if (!data) return <EmptyState title={t("noData")} />;

  return (
    <div className="space-y-4">
      <Card className="space-y-1 p-4">
        <p className="text-ui font-medium text-foreground">{data.grnNumber ?? data.id.slice(0, 8)}</p>
        <p className="text-caption text-muted-foreground">{data.status} · {data.receiptDate}</p>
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
              <div key={l.id} className="grid grid-cols-4 gap-2 text-caption">
                <span>#{l.lineNo}</span>
                <span>{l.deliveredQty}/{l.acceptedQty}/{l.rejectedQty}</span>
                <span>{l.unitCode}</span>
                <span>{l.condition}</span>
              </div>
            ))}
          </div>
        )}
      </Card>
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
