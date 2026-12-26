"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link } from "@/i18n/navigation";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useAuthStore } from "@/features/auth/store";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { cancelReturnNote, getReturnNote, postReturnNote } from "./api";
import { ReturnNoteForm } from "./return-note-form";
import { CancelReturnNoteDialog, ReturnNoteStatusChip } from "./return-note-shared";

export function ReturnNoteDetail({ id }: { id: string }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject } = useActiveProject();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.RETURN_NOTE_VIEW);
  const canEdit = useCan(PERMISSIONS.RETURN_NOTE_EDIT);
  const canPost = useCan(PERMISSIONS.RETURN_NOTE_POST);
  const canCancel = useCan(PERMISSIONS.RETURN_NOTE_CANCEL);

  const [editing, setEditing] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState("");

  const query = useQuery({
    queryKey: tenantQueryKey(tenantId, "return-note", id),
    queryFn: ({ signal }) => getReturnNote(id, signal),
    enabled: Boolean(tenantId && id && canView),
    staleTime: 30 * 1000,
  });

  const data = query.data;
  const invalidate = () => {
    qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "return-note", id) });
    if (data?.projectId) {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "return-notes", data.projectId) });
    }
  };

  const postMutation = useMutation({
    mutationFn: () => postReturnNote(id),
    onSuccess: () => {
      invalidate();
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const cancelMutation = useMutation({
    mutationFn: () => cancelReturnNote(id, { reason: cancelReason.trim() }),
    onSuccess: () => {
      invalidate();
      setCancelOpen(false);
      setCancelReason("");
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  if (!canView) return <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>;
  if (query.isLoading) {
    return (
      <div className="space-y-2" role="status">
        {[0, 1, 2].map((i) => (
          <Card key={i} className="h-16 animate-pulse" />
        ))}
      </div>
    );
  }
  if (query.isError) {
    return <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>;
  }
  if (!data) return <EmptyState title={t("noData")} />;

  if (editing) {
    return (
      <ReturnNoteForm
        existing={data}
        onDone={() => {
          setEditing(false);
          invalidate();
        }}
      />
    );
  }

  const canEditNow = data.status === "draft";
  const canCancelNow = data.status === "draft" || data.status === "posted";

  return (
    <div className="space-y-4">
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <Card className="space-y-3 p-4">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <p className="text-ui font-medium">{data.returnNumber ?? data.id.slice(0, 8)}</p>
            <p className="text-caption text-muted-foreground">
              {formatDateValue(data.returnDate, { locale, numerals })}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <ReturnNoteStatusChip status={data.status} />
            {canEdit && canEditNow ? (
              <Button size="sm" variant="outline" onClick={() => setEditing(true)}>
                {tCommon("edit")}
              </Button>
            ) : null}
            {canPost && canEditNow ? (
              <Button size="sm" disabled={postMutation.isPending} onClick={() => postMutation.mutate()}>
                {t("postReturnNote")}
              </Button>
            ) : null}
            {canCancel && canCancelNow ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setCancelReason("");
                  setCancelOpen(true);
                }}
              >
                {t("cancelReturnNote")}
              </Button>
            ) : null}
          </div>
        </div>

        <div className="grid gap-3 text-ui sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <span className="block text-caption text-muted-foreground">{t("returnReason")}</span>
            <span>{data.reason}</span>
          </div>
          <div>
            <span className="block text-caption text-muted-foreground">{t("returnComment")}</span>
            <span>{data.comment ?? "—"}</span>
          </div>
          <div>
            <span className="block text-caption text-muted-foreground">{t("returnedValue")}</span>
            <span className="num">
              {formatCurrency(data.totalAmount, activeProject?.contractCurrency ?? "", { locale, numerals })}
            </span>
          </div>
          <div>
            <span className="block text-caption text-muted-foreground">{t("postedAt")}</span>
            <span>
              {data.postedAt ? formatDateValue(data.postedAt, { locale, numerals }) : "—"}
            </span>
          </div>
        </div>

        {data.cancelReason ? (
          <p className="text-caption text-danger">{t("cancelReason")}: {data.cancelReason}</p>
        ) : null}

        <div className="flex flex-wrap gap-3">
          <Link
            href={`/procurement/goods-receipts/${data.goodsReceiptId}`}
            className="text-caption font-medium text-primary underline-offset-2 hover:underline"
          >
            {t("viewGoodsReceipt")}
          </Link>
          <Link
            href={`/procurement/purchase-orders/${data.purchaseOrderId}`}
            className="text-caption font-medium text-primary underline-offset-2 hover:underline"
          >
            {t("viewPurchaseOrder")}
          </Link>
        </div>
      </Card>

      <Card className="p-4">
        <p className="mb-2 text-ui font-medium">{t("lines")}</p>
        {data.lines.length === 0 ? (
          <EmptyState title={t("noData")} />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[560px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="px-2 py-2 text-start font-medium">#</th>
                  <th className="px-2 py-2 text-start font-medium">{t("purchaseOrderLine")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("qty")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("unitPrice")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("lineAmount")}</th>
                </tr>
              </thead>
              <tbody>
                {data.lines.map((line) => (
                  <tr key={line.id} className="border-b border-border last:border-0">
                    <td className="px-2 py-2">#{line.lineNo}</td>
                    <td className="px-2 py-2 text-muted-foreground">
                      PO line #{line.purchaseOrderLineNo}
                    </td>
                    <td className="px-2 py-2"><span className="num">{line.quantity} {line.unitCode}</span></td>
                    <td className="px-2 py-2"><span className="num">{line.unitPrice}</span></td>
                    <td className="px-2 py-2"><span className="num">{line.lineAmount}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <CancelReturnNoteDialog
        open={cancelOpen}
        onOpenChange={setCancelOpen}
        reason={cancelReason}
        onReasonChange={setCancelReason}
        loading={cancelMutation.isPending}
        onConfirm={() => cancelMutation.mutate()}
      />
    </div>
  );
}
