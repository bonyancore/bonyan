"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { listGoodsReceipts, postGoodsReceipt, type GoodsReceiptSummary } from "./api";
import { GoodsReceiptCreateForm } from "./goods-receipt-create-form";

export function GoodsReceiptsList() {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.GOODS_RECEIPT_VIEW);
  const canPost = useCan(PERMISSIONS.GOODS_RECEIPT_POST);
  const canCreate = useCan(PERMISSIONS.GOODS_RECEIPT_CREATE);

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", activeProjectId),
    queryFn: ({ signal }) =>
      listGoodsReceipts({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const postMutation = useMutation({
    mutationFn: (r: GoodsReceiptSummary) => postGoodsReceipt(r.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "goods-receipts", activeProjectId) });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows: GoodsReceiptSummary[] = data?.items ?? [];

  if (!canView) return null;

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
        <GoodsReceiptCreateForm onDone={() => setShowCreate(false)} />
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
        <EmptyState title={t("goodsReceiptsEmpty")} />
      ) : (
        <div className="space-y-2">
          {rows.map((r) => (
            <Card key={r.id} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <p className="truncate text-ui font-medium text-foreground">
                  {r.grnNumber ?? r.id.slice(0, 8)}
                </p>
                <p className="text-caption text-muted-foreground">
                  {r.status} · {r.receiptDate}
                </p>
              </div>
              {canPost && r.status === "Draft" ? (
                <Button
                  size="sm"
                  variant="outline"
                  disabled={postMutation.isPending}
                  onClick={() => postMutation.mutate(r)}
                >
                  {t("post")}
                </Button>
              ) : null}
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
