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
import { listSupplierInvoices, rematchSupplierInvoice, type SupplierInvoiceSummary } from "./api";
import { SupplierInvoiceCreateForm } from "./supplier-invoice-create-form";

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

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId),
    queryFn: ({ signal }) =>
      listSupplierInvoices({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const rematchMutation = useMutation({
    mutationFn: (r: SupplierInvoiceSummary) => rematchSupplierInvoice(r.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId) });
      setActionError(null);
    },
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
                <p className="truncate text-ui font-medium text-foreground">
                  {r.supplierInvoiceNumber}
                  {r.invoiceNumber ? ` (${r.invoiceNumber})` : ""}
                </p>
                <p className="text-caption text-muted-foreground">
                  {r.status} · {r.currency} {r.totalAmount}
                </p>
              </div>
              {canMatch && r.status !== "Posted" && r.status !== "Cancelled" ? (
                <Button
                  size="sm"
                  variant="outline"
                  disabled={rematchMutation.isPending}
                  onClick={() => rematchMutation.mutate(r)}
                >
                  {t("rematch")}
                </Button>
              ) : null}
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
