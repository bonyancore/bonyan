"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { Link } from "@/i18n/navigation";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  listSupplierInvoices,
  rematchSupplierInvoice,
  disputeSupplierInvoice,
  approveSupplierInvoice,
  postSupplierInvoice,
  holdSupplierInvoice,
  releaseHoldSupplierInvoice,
  rejectSupplierInvoice,
  cancelSupplierInvoice,
  type SupplierInvoiceSummary,
} from "./api";
import { SupplierInvoiceCreateForm } from "./supplier-invoice-create-form";

type ReasonKind = "dispute" | "hold" | "reject" | "cancel";

export function SupplierInvoicesList() {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.SUPPLIER_INVOICE_VIEW);
  const canMatch = useCan(PERMISSIONS.SUPPLIER_INVOICE_MATCH);
  const canCreate = useCan(PERMISSIONS.SUPPLIER_INVOICE_CREATE);
  const canDispute = useCan(PERMISSIONS.SUPPLIER_INVOICE_DISPUTE);
  const canApprove = useCan(PERMISSIONS.SUPPLIER_INVOICE_APPROVE);
  const canPost = useCan(PERMISSIONS.SUPPLIER_INVOICE_POST);
  const canHold = useCan(PERMISSIONS.SUPPLIER_INVOICE_HOLD);
  const canReject = useCan(PERMISSIONS.SUPPLIER_INVOICE_REJECT);

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [reasonTarget, setReasonTarget] = useState<{ row: SupplierInvoiceSummary; kind: ReasonKind } | null>(null);
  const [reason, setReason] = useState("");

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId),
    queryFn: ({ signal }) =>
      listSupplierInvoices({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const invalidate = () => qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId) });

  const rematchMutation = useMutation({
    mutationFn: (r: SupplierInvoiceSummary) => rematchSupplierInvoice(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });
  const approveMutation = useMutation({
    mutationFn: (r: SupplierInvoiceSummary) => approveSupplierInvoice(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });
  const postMutation = useMutation({
    mutationFn: (r: SupplierInvoiceSummary) => postSupplierInvoice(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });
  const releaseHoldMutation = useMutation({
    mutationFn: (r: SupplierInvoiceSummary) => releaseHoldSupplierInvoice(r.id),
    onSuccess: () => { invalidate(); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reasonMutation = useMutation({
    mutationFn: () => {
      const r = reasonTarget!.row;
      switch (reasonTarget!.kind) {
        case "dispute": return disputeSupplierInvoice(r.id, reason);
        case "hold": return holdSupplierInvoice(r.id, reason);
        case "reject": return rejectSupplierInvoice(r.id, reason);
        case "cancel": return cancelSupplierInvoice(r.id, reason);
      }
    },
    onSuccess: () => { invalidate(); setReasonTarget(null); setReason(""); setActionError(null); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows: SupplierInvoiceSummary[] = data?.items ?? [];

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
        <SupplierInvoiceCreateForm onDone={() => setShowCreate(false)} />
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
        <EmptyState title={t("supplierInvoicesEmpty")} />
      ) : (
        <div className="space-y-2">
          {rows.map((r) => (
            <Card key={r.id} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <Link
                  href={`/procurement/supplier-invoices/${r.id}`}
                  className="truncate text-ui font-medium text-primary underline-offset-2 hover:underline"
                >
                  {r.supplierInvoiceNumber}
                  {r.invoiceNumber ? ` (${r.invoiceNumber})` : ""}
                </Link>
                <p className="text-caption text-muted-foreground">
                  {r.status} · {r.currency} {r.totalAmount}
                </p>
              </div>
              <div className="flex shrink-0 flex-wrap gap-2">
                {canMatch && r.status !== "Posted" && r.status !== "Cancelled" ? (
                  <Button size="sm" variant="outline" disabled={rematchMutation.isPending} onClick={() => rematchMutation.mutate(r)}>
                    {t("rematch")}
                  </Button>
                ) : null}
                {canApprove && (r.status === "Matched" || r.status === "RequiresReview") ? (
                  <Button size="sm" variant="outline" disabled={approveMutation.isPending} onClick={() => approveMutation.mutate(r)}>
                    {t("approveForPayment")}
                  </Button>
                ) : null}
                {canPost && r.status === "Approved" ? (
                  <Button size="sm" variant="outline" disabled={postMutation.isPending} onClick={() => postMutation.mutate(r)}>
                    {t("postInvoice")}
                  </Button>
                ) : null}
                {canHold && r.status !== "Posted" && r.status !== "Cancelled" ? (
                  <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ row: r, kind: "hold" }); }}>
                    {t("hold")}
                  </Button>
                ) : null}
                {canHold && r.status === "OnHold" ? (
                  <Button size="sm" variant="outline" disabled={releaseHoldMutation.isPending} onClick={() => releaseHoldMutation.mutate(r)}>
                    {t("releaseHold")}
                  </Button>
                ) : null}
                {canDispute && r.status !== "Posted" && r.status !== "Cancelled" ? (
                  <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ row: r, kind: "dispute" }); }}>
                    {t("dispute")}
                  </Button>
                ) : null}
                {canReject && r.status !== "Posted" && r.status !== "Cancelled" ? (
                  <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ row: r, kind: "reject" }); }}>
                    {t("reject")}
                  </Button>
                ) : null}
                {canReject && r.status !== "Posted" && r.status !== "Cancelled" ? (
                  <Button size="sm" variant="outline" onClick={() => { setReason(""); setReasonTarget({ row: r, kind: "cancel" }); }}>
                    {tCommon("cancel")}
                  </Button>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}

      <ConfirmDialog
        open={Boolean(reasonTarget)}
        onOpenChange={(o) => !o && setReasonTarget(null)}
        title={reasonTarget?.kind === "dispute" ? t("dispute") : reasonTarget?.kind === "hold" ? t("hold") : reasonTarget?.kind === "reject" ? t("reject") : tCommon("cancel")}
        confirmLabel={reasonTarget?.kind === "dispute" ? t("dispute") : reasonTarget?.kind === "hold" ? t("hold") : reasonTarget?.kind === "reject" ? t("reject") : tCommon("cancel")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={reasonMutation.isPending}
        onConfirm={() => reasonMutation.mutate()}
      >
        <Field label={t("reason")}>
          <Input value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
