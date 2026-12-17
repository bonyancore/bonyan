"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { formatCurrency } from "@/lib/format";
import type { PurchaseOrder, PurchaseOrderVersion } from "../api";
import { etagFor } from "../model";
import { useReplacePurchaseOrderAmendment } from "../queries";
import { poStatusLabelKey, poStatusTone } from "../status";

interface LineDraft {
  quantity: string;
  unitPrice: string;
  discountPct: string;
  vatRatePct: string;
}

interface PurchaseOrderAmendmentPanelProps {
  order: PurchaseOrder;
  current: PurchaseOrderVersion | undefined;
  pending: PurchaseOrderVersion;
  canEdit: boolean;
  numerals: string | null;
  onError: (err: unknown) => void;
  onSaved: () => void;
}

export function PurchaseOrderAmendmentPanel({
  order,
  current,
  pending,
  canEdit,
  numerals,
  onError,
  onSaved,
}: PurchaseOrderAmendmentPanelProps) {
  const t = useTranslations("purchaseOrders");
  const locale = useLocale();
  const replaceMutation = useReplacePurchaseOrderAmendment(order.projectId);

  const [editing, setEditing] = useState(false);
  const [transportAmount, setTransportAmount] = useState(String(pending.transportAmount));
  const [headerDiscountAmount, setHeaderDiscountAmount] = useState(
    String(pending.headerDiscountAmount),
  );
  const [lineDrafts, setLineDrafts] = useState<LineDraft[]>(() =>
    pending.lines.map((line) => ({
      quantity: String(line.quantity),
      unitPrice: String(line.unitPrice),
      discountPct: String(line.discountPct),
      vatRatePct: String(line.vatRatePct),
    })),
  );

  const delta =
    current != null ? pending.totalAmount - current.totalAmount : null;

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await replaceMutation.mutateAsync({
        id: order.id,
        ifMatch: etagFor(order.rowVersion),
        body: {
          orderDate: pending.orderDate,
          currency: pending.currency,
          fxRate: pending.fxRate,
          headerDiscountAmount: Number(headerDiscountAmount),
          transportAmount: Number(transportAmount),
          transportVatRatePct: pending.transportVatRatePct,
          paymentTermsCode: pending.paymentTermsCode,
          creditDays: pending.creditDays,
          otherChargesAmount: pending.otherChargesAmount,
          lines: pending.lines.map((line, idx) => {
            const draft = lineDrafts[idx];
            const nextQty = Number(draft?.quantity ?? line.quantity);
            return {
              purchaseRequestLineId: line.purchaseRequestLineId,
              quoteLineId: line.quoteLineId,
              materialId: line.materialId,
              description: line.description,
              quantity: nextQty,
              unitCode: line.unitCode,
              unitPrice: Number(draft?.unitPrice ?? line.unitPrice),
              discountPct: Number(draft?.discountPct ?? line.discountPct),
              vatRatePct: Number(draft?.vatRatePct ?? line.vatRatePct),
              workPackageId: line.workPackageId,
              costCodeId: line.costCodeId,
              neededByDate: line.neededByDate,
              receiptRequired: line.receiptRequired,
              leadTimeDays: line.leadTimeDays,
              schedule:
                line.schedule.length > 0
                  ? line.schedule.map((slot, sIdx) => ({
                      plannedDate: slot.plannedDate,
                      plannedQuantity: sIdx === 0 ? nextQty : 0,
                    }))
                  : [{ plannedDate: line.neededByDate, plannedQuantity: nextQty }],
            };
          }),
        },
      });
      setEditing(false);
      onSaved();
    } catch (err) {
      onError(err);
    }
  };

  return (
    <Card className="space-y-4 border-s-4 border-primary p-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h2 className="text-h2 text-foreground">
            {t("amendmentTitle", { version: pending.versionNo })}
          </h2>
          <StatusChip tone={poStatusTone(pending.status)}>
            {t(poStatusLabelKey(pending.status))}
          </StatusChip>
        </div>
        {canEdit ? (
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => setEditing((prev) => !prev)}
          >
            {editing ? t("cancel") : t("editAmendment")}
          </Button>
        ) : null}
      </div>

      {pending.changeReason ? (
        <div>
          <Overline>{t("amendmentReason")}</Overline>
          <p className="text-ui text-foreground">{pending.changeReason}</p>
        </div>
      ) : null}

      <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
        {current ? (
          <div>
            <Overline>{t("previousTotal")}</Overline>
            <p className="num text-ui font-medium text-muted-foreground">
              {formatCurrency(current.totalAmount, current.currency, { locale, numerals })}
            </p>
          </div>
        ) : null}
        <div>
          <Overline>{t("amendedTotal")}</Overline>
          <p className="num text-ui font-semibold text-foreground">
            {formatCurrency(pending.totalAmount, pending.currency, { locale, numerals })}
          </p>
        </div>
        {delta !== null ? (
          <div>
            <Overline>{t("amendmentDelta")}</Overline>
            <p className="num text-ui font-medium text-foreground">
              {delta >= 0 ? "+" : ""}
              {formatCurrency(delta, pending.currency, { locale, numerals })}
            </p>
          </div>
        ) : null}
      </div>

      {editing ? (
        <form onSubmit={handleSave} className="space-y-4 border-t border-border pt-4">
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="amend-transport" label={t("transport")}>
              <Input
                id="amend-transport"
                type="number"
                step="any"
                value={transportAmount}
                onChange={(e) => setTransportAmount(e.target.value)}
              />
            </Field>
            <Field id="amend-discount" label={t("headerDiscount")}>
              <Input
                id="amend-discount"
                type="number"
                step="any"
                value={headerDiscountAmount}
                onChange={(e) => setHeaderDiscountAmount(e.target.value)}
              />
            </Field>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-start text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th className="px-2 py-2 text-start font-medium">{t("description")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("quantity")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("unitPrice")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("discountPct")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("vatRatePct")}</th>
                </tr>
              </thead>
              <tbody>
                {pending.lines.map((line, idx) => {
                  const draft = lineDrafts[idx];
                  if (!draft) return null;
                  const update = (patch: Partial<LineDraft>) =>
                    setLineDrafts((prev) =>
                      prev.map((item, i) => (i === idx ? { ...item, ...patch } : item)),
                    );
                  return (
                    <tr key={line.id} className="border-b border-border/60 last:border-0">
                      <td className="px-2 py-2 text-foreground">{line.description}</td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-24"
                          type="number"
                          step="any"
                          value={draft.quantity}
                          onChange={(e) => update({ quantity: e.target.value })}
                        />
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-28"
                          type="number"
                          step="any"
                          value={draft.unitPrice}
                          onChange={(e) => update({ unitPrice: e.target.value })}
                        />
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-20"
                          type="number"
                          step="any"
                          value={draft.discountPct}
                          onChange={(e) => update({ discountPct: e.target.value })}
                        />
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-20"
                          type="number"
                          step="any"
                          value={draft.vatRatePct}
                          onChange={(e) => update({ vatRatePct: e.target.value })}
                        />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>

          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" size="sm" onClick={() => setEditing(false)}>
              {t("cancel")}
            </Button>
            <Button type="submit" size="sm" disabled={replaceMutation.isPending}>
              {replaceMutation.isPending ? t("savingAmendment") : t("saveAmendment")}
            </Button>
          </div>
        </form>
      ) : null}
    </Card>
  );
}
