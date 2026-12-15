"use client";

import { useState, useMemo } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { Link } from "@/i18n/navigation";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
import { Pagination } from "@/components/ui/pagination";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { listGoodsReceipts, postGoodsReceipt, reverseGoodsReceipt, discardGoodsReceipt, type GoodsReceiptSummary } from "./api";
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
  const canReverse = useCan(PERMISSIONS.GOODS_RECEIPT_REVERSE);
  const canEdit = useCan(PERMISSIONS.GOODS_RECEIPT_EDIT);

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [reasonTarget, setReasonTarget] = useState<GoodsReceiptSummary | null>(null);
  const [reason, setReason] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [search, setSearch] = useState("");

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", activeProjectId, page, pageSize),
    queryFn: ({ signal }) =>
      listGoodsReceipts({ projectId: activeProjectId!, page, pageSize }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const invalidate = () => qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "goods-receipts", activeProjectId) });

  const postMutation = useMutation({
    mutationFn: (r: GoodsReceiptSummary) => postGoodsReceipt(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reverseMutation = useMutation({
    mutationFn: () => reverseGoodsReceipt(reasonTarget!.id, reason),
    onSuccess: () => { invalidate(); setReasonTarget(null); setReason(""); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const discardMutation = useMutation({
    mutationFn: (r: GoodsReceiptSummary) => discardGoodsReceipt(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const allRows: GoodsReceiptSummary[] = data?.items ?? [];
  const rows = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return allRows;
    return allRows.filter((r) =>
      (r.grnNumber ?? r.id).toLowerCase().includes(q) || r.status.toLowerCase().includes(q),
    );
  }, [allRows, search]);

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
      <div className="flex items-center gap-2">
        <Input
          className="h-9 max-w-xs"
          placeholder={tCommon("search")}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>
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
                <Link
                  href={`/procurement/goods-receipts/${r.id}`}
                  className="truncate text-ui font-medium text-primary underline-offset-2 hover:underline"
                >
                  {r.grnNumber ?? r.id.slice(0, 8)}
                </Link>
                <p className="text-caption text-muted-foreground">
                  {r.status} · {r.receiptDate}
                </p>
              </div>
              <div className="flex shrink-0 gap-2">
                {canPost && r.status === "Draft" ? (
                  <Button size="sm" variant="outline" disabled={postMutation.isPending} onClick={() => postMutation.mutate(r)}>
                    {t("post")}
                  </Button>
                ) : null}
                {canEdit && r.status === "Draft" ? (
                  <Button size="sm" variant="outline" disabled={discardMutation.isPending} onClick={() => discardMutation.mutate(r)}>
                    {t("discard")}
                  </Button>
                ) : null}
                {canReverse && r.status === "Posted" ? (
                  <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget(r); }}>
                    {t("reverse")}
                  </Button>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}
      {!isLoading && !isError && (data?.totalCount ?? 0) > 0 ? (
        <Pagination
          page={page}
          pageSize={pageSize}
          totalCount={data?.totalCount ?? 0}
          onPageChange={setPage}
          onPageSizeChange={(s) => { setPageSize(s); setPage(1); }}
        />
      ) : null}

      <ConfirmDialog
        open={Boolean(reasonTarget)}
        onOpenChange={(o) => !o && setReasonTarget(null)}
        title={t("reverseGoodsReceipt")}
        confirmLabel={t("reverse")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={reverseMutation.isPending}
        onConfirm={() => reverseMutation.mutate()}
      >
        <Field label={t("reason")}>
          <Input value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
