"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { resolveErrorKey } from "@/lib/api/errors";
import { listSuppliers } from "@/features/suppliers/api";
import { listSupplierInvoices } from "@/features/supplier-invoices/api";
import { createPaymentBatch } from "./api";

export function PaymentBatchCreateForm({ onDone }: { onDone: () => void }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();

  const [currency, setCurrency] = useState("USD");
  const [supplierId, setSupplierId] = useState("");
  const [scheduledDate, setScheduledDate] = useState(new Date().toISOString().slice(0, 10));
  const [method, setMethod] = useState("bank_transfer");
  const [invoiceId, setInvoiceId] = useState("");
  const [cashAmount, setCashAmount] = useState(0);
  const [error, setError] = useState<string | null>(null);

  const { data: suppliers } = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers-all"),
    queryFn: ({ signal }) => listSuppliers(undefined, undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 60 * 1000,
  });

  const { data: invoices } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId),
    queryFn: ({ signal }) => listSupplierInvoices({ projectId: activeProjectId! }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 30 * 1000,
  });

  const approvedInvoices =     (invoices?.items ?? []).filter(
    (i: { id: string; status: string; supplierInvoiceNumber: string }) => i.status === "Approved" || i.status === "Posted",
  );

  const createMutation = useMutation({
    mutationFn: () =>
      createPaymentBatch({
        projectId: activeProjectId!,
        currency,
        payments: [
          {
            supplierId,
            scheduledDate,
            method,
            allocations: [{ invoiceId, cashAmount }],
          },
        ],
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId) });
      onDone();
    },
    onError: (err) => setError(tErrors(resolveErrorKey(err))),
  });

  return (
    <div className="space-y-4">
      {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
      <Card className="space-y-3 p-4">
        <Field label={t("currency")}>
          <Input value={currency} onChange={(e) => setCurrency(e.target.value)} />
        </Field>
        <Field label={t("supplier")}>
          <select
            className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={supplierId}
            onChange={(e) => setSupplierId(e.target.value)}
          >
            <option value="">—</option>
            {(suppliers ?? []).map((s: { partyId: string; partyNo: string }) => (
              <option key={s.partyId} value={s.partyId}>
                {s.partyNo}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t("scheduledDate")}>
          <Input type="date" value={scheduledDate} onChange={(e) => setScheduledDate(e.target.value)} />
        </Field>
        <Field label={t("method")}>
          <Input value={method} onChange={(e) => setMethod(e.target.value)} />
        </Field>
        <Field label={t("invoice")}>
          <select
            className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={invoiceId}
            onChange={(e) => setInvoiceId(e.target.value)}
          >
            <option value="">—</option>
            {approvedInvoices.map((i: { id: string; supplierInvoiceNumber: string }) => (
              <option key={i.id} value={i.id}>
                {i.supplierInvoiceNumber}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t("cashAmount")}>
          <Input type="number" value={cashAmount} onChange={(e) => setCashAmount(Number(e.target.value))} />
        </Field>
      </Card>

      <div className="flex gap-2">
        <Button
          disabled={!supplierId || !invoiceId || cashAmount <= 0 || createMutation.isPending}
          onClick={() => createMutation.mutate()}
        >
          {tCommon("save")}
        </Button>
        <Button variant="outline" onClick={onDone}>
          {tCommon("cancel")}
        </Button>
      </div>
    </div>
  );
}
