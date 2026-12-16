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

interface Allocation { invoiceId: string; cashAmount: number; }
interface Payment { supplierId: string; scheduledDate: string; method: string; allocations: Allocation[]; }

export function PaymentBatchCreateForm({ onDone }: { onDone: () => void }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();

  const [currency, setCurrency] = useState("USD");
  const [payments, setPayments] = useState<Payment[]>([
    { supplierId: "", scheduledDate: new Date().toISOString().slice(0, 10), method: "bank_transfer", allocations: [{ invoiceId: "", cashAmount: 0 }] },
  ]);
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

  const approvedInvoices = (invoices?.items ?? []).filter(
    (i: { id: string; status: string; supplierInvoiceNumber: string }) => i.status === "Approved" || i.status === "Posted",
  );

  const updatePayment = (idx: number, patch: Partial<Payment>) => {
    setPayments((prev) => prev.map((p, i) => (i === idx ? { ...p, ...patch } : p)));
  };
  const updateAllocation = (pIdx: number, aIdx: number, patch: Partial<Allocation>) => {
    setPayments((prev) =>
      prev.map((p, i) =>
        i === pIdx
          ? { ...p, allocations: p.allocations.map((a, j) => (j === aIdx ? { ...a, ...patch } : a)) }
          : p,
      ),
    );
  };
  const addPayment = () =>
    setPayments((prev) => [...prev, { supplierId: "", scheduledDate: new Date().toISOString().slice(0, 10), method: "bank_transfer", allocations: [{ invoiceId: "", cashAmount: 0 }] }]);
  const removePayment = (idx: number) =>
    setPayments((prev) => prev.filter((_, i) => i !== idx));
  const addAllocation = (pIdx: number) =>
    setPayments((prev) =>
      prev.map((p, i) => (i === pIdx ? { ...p, allocations: [...p.allocations, { invoiceId: "", cashAmount: 0 }] } : p)),
    );
  const removeAllocation = (pIdx: number, aIdx: number) =>
    setPayments((prev) =>
      prev.map((p, i) =>
        i === pIdx ? { ...p, allocations: p.allocations.filter((_, j) => j !== aIdx) } : p,
      ),
    );

  const createMutation = useMutation({
    mutationFn: () =>
      createPaymentBatch({
        projectId: activeProjectId!,
        currency,
        payments: payments.map((p) => ({
          supplierId: p.supplierId,
          scheduledDate: p.scheduledDate,
          method: p.method,
          allocations: p.allocations.map((a) => ({ invoiceId: a.invoiceId, cashAmount: a.cashAmount })),
        })),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "payment-batches", activeProjectId) });
      onDone();
    },
    onError: (err) => setError(tErrors(resolveErrorKey(err))),
  });

  const valid =
    payments.length > 0 &&
    payments.every(
      (p) =>
        p.supplierId &&
        p.allocations.length > 0 &&
        p.allocations.every((a) => a.invoiceId && a.cashAmount > 0),
    );

  return (
    <div className="space-y-4">
      {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
      <Card className="space-y-3 p-4">
        <Field label={t("currency")}>
          <Input value={currency} onChange={(e) => setCurrency(e.target.value)} />
        </Field>
      </Card>

      {payments.map((p, pIdx) => (
        <Card key={pIdx} className="space-y-3 p-4">
          <div className="flex items-center justify-between">
            <p className="text-ui font-medium">{t("paymentN")} {pIdx + 1}</p>
            {payments.length > 1 ? (
              <Button size="sm" variant="outline" onClick={() => removePayment(pIdx)}>
                {tCommon("cancel")}
              </Button>
            ) : null}
          </div>
          <Field label={t("supplier")}>
            <select
              className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
              value={p.supplierId}
              onChange={(e) => updatePayment(pIdx, { supplierId: e.target.value })}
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
            <Input type="date" value={p.scheduledDate} onChange={(e) => updatePayment(pIdx, { scheduledDate: e.target.value })} />
          </Field>
          <Field label={t("method")}>
            <Input value={p.method} onChange={(e) => updatePayment(pIdx, { method: e.target.value })} />
          </Field>

          <div className="space-y-2">
            <p className="text-caption font-medium text-muted-foreground">{t("allocations")}</p>
            {p.allocations.map((a, aIdx) => (
              <div key={aIdx} className="grid grid-cols-3 gap-2">
                <select
                  className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
                  value={a.invoiceId}
                  onChange={(e) => updateAllocation(pIdx, aIdx, { invoiceId: e.target.value })}
                >
                  <option value="">—</option>
                  {approvedInvoices.map((i: { id: string; supplierInvoiceNumber: string }) => (
                    <option key={i.id} value={i.id}>
                      {i.supplierInvoiceNumber}
                    </option>
                  ))}
                </select>
                <Input
                  type="number"
                  value={a.cashAmount}
                  onChange={(e) => updateAllocation(pIdx, aIdx, { cashAmount: Number(e.target.value) })}
                  placeholder={t("cashAmount")}
                />
                {p.allocations.length > 1 ? (
                  <Button size="sm" variant="outline" onClick={() => removeAllocation(pIdx, aIdx)}>
                    {tCommon("cancel")}
                  </Button>
                ) : (
                  <span />
                )}
              </div>
            ))}
            <Button size="sm" variant="outline" onClick={() => addAllocation(pIdx)}>
              {tCommon("add")}
            </Button>
          </div>
        </Card>
      ))}

      <div className="flex gap-2">
        <Button size="sm" variant="outline" onClick={addPayment}>
          {t("addPayment")}
        </Button>
      </div>

      <div className="flex gap-2">
        <Button disabled={!valid || createMutation.isPending} onClick={() => createMutation.mutate()}>
          {tCommon("save")}
        </Button>
        <Button variant="outline" onClick={onDone}>
          {tCommon("cancel")}
        </Button>
      </div>
    </div>
  );
}
