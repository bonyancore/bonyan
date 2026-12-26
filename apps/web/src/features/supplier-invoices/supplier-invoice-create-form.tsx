"use client";

import { useState, useEffect, useRef } from "react";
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
import { listPurchaseOrders, getPurchaseOrder } from "@/features/purchase-orders/api";
import { createSupplierInvoice, getSupplierInvoice, updateSupplierInvoice, type UpdateSupplierInvoiceRequestBody } from "./api";

export function SupplierInvoiceCreateForm({ onDone, invoiceId }: { onDone: () => void; invoiceId?: string }) {
  const isEdit = Boolean(invoiceId);
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();

  const { data: existingInvoice } = useQuery({
    queryKey: tenantQueryKey(tenantId, "supplier-invoice", invoiceId ?? ""),
    queryFn: ({ signal }) => getSupplierInvoice(invoiceId!, signal),
    enabled: Boolean(tenantId && invoiceId),
    staleTime: 30 * 1000,
  });

  const [poId, setPoId] = useState("");
  const [supplierInvoiceNumber, setSupplierInvoiceNumber] = useState("");
  const [invoiceDate, setInvoiceDate] = useState(new Date().toISOString().slice(0, 10));
  const [deductionAmount, setDeductionAmount] = useState(0);
  const [comment, setComment] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [initialized, setInitialized] = useState(false);
  const [lines, setLines] = useState<
    { purchaseOrderLineId: string; purchaseOrderLineNo: number; description: string; quantity: number; unitCode: string; unitPrice: number; taxRatePct: number }[]
  >([]);

  useEffect(() => {
    if (!isEdit || initialized || !existingInvoice) return;
    const inv = existingInvoice;
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setPoId(inv.purchaseOrderId);
    setSupplierInvoiceNumber(inv.supplierInvoiceNumber);
    setInvoiceDate(inv.invoiceDate);
    setDeductionAmount(inv.deductionAmount);
    setComment("");
    setLines(
      inv.lines.map((l) => ({
        purchaseOrderLineId: l.purchaseOrderLineId,
        purchaseOrderLineNo: l.purchaseOrderLineNo,
        description: l.description,
        quantity: l.quantity,
        unitCode: l.unitCode,
        unitPrice: l.unitPrice,
        taxRatePct: l.taxRatePct,
      })),
    );
    setInitialized(true);
  }, [isEdit, initialized, existingInvoice]);

  const { data: poList } = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-orders", activeProjectId),
    queryFn: ({ signal }) => listPurchaseOrders(activeProjectId!, { pageSize: 100 }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 30 * 1000,
  });

  const { data: poDetail } = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", poId),
    queryFn: ({ signal }) => getPurchaseOrder(poId, signal),
    enabled: Boolean(poId),
    staleTime: 30 * 1000,
  });

  const issuedPos = (poList?.data?.items ?? []).filter((p) => p.status === "issued" || p.status === "approved" || p.status === "acknowledged" || p.status === "partly_received" || p.status === "received");
  const currentVersion = poDetail?.data?.versions?.find((v) => v.versionNo === poDetail.data?.currentVersionNo);

  const filledForPo = useRef<string | null>(null);
  useEffect(() => {
    if (isEdit) return;
    if (!currentVersion || !poId) return;
    if (filledForPo.current === poId) return;
    filledForPo.current = poId;
    setLines(
      currentVersion.lines.map((l) => ({
        purchaseOrderLineId: l.id,
        purchaseOrderLineNo: l.lineNo,
        description: l.description,
        quantity: l.quantity,
        unitCode: l.unitCode,
        unitPrice: l.unitPrice,
        taxRatePct: l.vatRatePct,
      })),
    );
  }, [isEdit, currentVersion, poId]);

  const createMutation = useMutation({
    mutationFn: () => {
      const body = {
        deductionAmount,
        comment: comment || null,
        printedGrossAmount: null,
        lines: lines.map((l) => ({
          purchaseOrderLineId: l.purchaseOrderLineId,
          purchaseOrderLineNo: l.purchaseOrderLineNo,
          description: l.description,
          quantity: l.quantity,
          unitCode: l.unitCode,
          unitPrice: l.unitPrice,
          taxRatePct: l.taxRatePct,
        })),
      };
      if (isEdit && invoiceId) {
        return updateSupplierInvoice(invoiceId, body as unknown as UpdateSupplierInvoiceRequestBody);
      }
      return createSupplierInvoice({
        projectId: activeProjectId!,
        purchaseOrderId: poId,
        supplierInvoiceNumber,
        invoiceDate,
        currency: currentVersion?.currency ?? "USD",
        deductionAmount,
        comment: comment || undefined,
        lines,
      });
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "supplier-invoices", activeProjectId) });
      if (invoiceId) qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "supplier-invoice", invoiceId) });
      onDone();
    },
    onError: (err) => setError(tErrors(resolveErrorKey(err))),
  });

  return (
    <div className="space-y-4">
      {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
      <Card className="space-y-3 p-4">
        <Field label={t("purchaseOrder")}>
          <select
            className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={poId}
            onChange={(e) => {
              setPoId(e.target.value);
              setLines([]);
            }}
          >
            <option value="">—</option>
            {issuedPos.map((p) => (
              <option key={p.id} value={p.id}>
                {p.poNumber}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t("supplierInvoiceNumber")}>
          <Input value={supplierInvoiceNumber} onChange={(e) => setSupplierInvoiceNumber(e.target.value)} />
        </Field>
        <Field label={t("invoiceDate")}>
          <Input type="date" value={invoiceDate} onChange={(e) => setInvoiceDate(e.target.value)} />
        </Field>
        <Field label={t("deductionAmount")}>
          <Input type="number" value={deductionAmount} onChange={(e) => setDeductionAmount(Number(e.target.value))} />
        </Field>
        <Field label={t("comment")}>
          <Input value={comment} onChange={(e) => setComment(e.target.value)} />
        </Field>
      </Card>

      {lines.length > 0 ? (
        <Card className="space-y-2 p-4">
          <p className="text-ui font-medium">{t("lines")}</p>
          {lines.map((l, idx) => (
            <div key={idx} className="grid grid-cols-4 gap-2">
              <Input
                type="number"
                value={l.quantity}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, quantity: v } : x)));
                }}
                placeholder={t("qty")}
              />
              <Input
                value={l.unitCode}
                onChange={(e) => {
                  const v = e.target.value;
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, unitCode: v } : x)));
                }}
                placeholder={t("unit")}
              />
              <Input
                type="number"
                value={l.unitPrice}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, unitPrice: v } : x)));
                }}
                placeholder={t("unitPrice")}
              />
              <Input
                type="number"
                value={l.taxRatePct}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, taxRatePct: v } : x)));
                }}
                placeholder={t("taxPct")}
              />
            </div>
          ))}
        </Card>
      ) : null}

      <div className="flex gap-2">
        <Button
          disabled={!poId || !supplierInvoiceNumber || lines.length === 0 || createMutation.isPending}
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
