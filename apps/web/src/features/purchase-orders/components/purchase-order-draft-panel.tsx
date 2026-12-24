"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import type { PurchaseOrder, PurchaseOrderVersion } from "../api";
import { etagFor } from "../model";
import { useReplacePurchaseOrderDraft } from "../queries";

interface LineDraft {
  description: string;
  quantity: string;
  unitPrice: string;
  discountPct: string;
  vatRatePct: string;
}

interface PurchaseOrderDraftPanelProps {
  order: PurchaseOrder;
  version: PurchaseOrderVersion;
  onError: (err: unknown) => void;
  onSaved: () => void;
}

export function PurchaseOrderDraftPanel({
  order,
  version,
  onError,
  onSaved,
}: PurchaseOrderDraftPanelProps) {
  const t = useTranslations("purchaseOrders");
  const replaceMutation = useReplacePurchaseOrderDraft(order.projectId);

  const [editing, setEditing] = useState(false);
  const [paymentTermsCode, setPaymentTermsCode] = useState(version.paymentTermsCode ?? "");
  const [creditDays, setCreditDays] = useState(String(version.creditDays ?? 0));
  const [headerDiscountAmount, setHeaderDiscountAmount] = useState(
    String(version.headerDiscountAmount ?? 0),
  );
  const [transportAmount, setTransportAmount] = useState(String(version.transportAmount ?? 0));
  const [lineDrafts, setLineDrafts] = useState<LineDraft[]>(() =>
    version.lines.map((line) => ({
      description: line.description,
      quantity: String(line.quantity),
      unitPrice: String(line.unitPrice),
      discountPct: String(line.discountPct),
      vatRatePct: String(line.vatRatePct),
    })),
  );

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await replaceMutation.mutateAsync({
        id: order.id,
        ifMatch: etagFor(order.rowVersion),
        body: {
          orderDate: version.orderDate,
          currency: version.currency,
          fxRate: version.fxRate,
          headerDiscountAmount: Number(headerDiscountAmount) || 0,
          transportAmount: Number(transportAmount) || 0,
          transportVatRatePct: version.transportVatRatePct,
          paymentTermsCode: paymentTermsCode.trim() || null,
          creditDays: Number(creditDays) || 0,
          otherChargesAmount: version.otherChargesAmount,
          lines: version.lines.map((line, idx) => {
            const draft = lineDrafts[idx];
            const nextQty = Number(draft?.quantity ?? line.quantity);
            return {
              purchaseRequestLineId: line.purchaseRequestLineId,
              quoteLineId: line.quoteLineId,
              materialId: line.materialId,
              description: draft?.description?.trim() || line.description,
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

  if (!editing) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-2 p-4">
        <span className="text-caption text-muted-foreground">{t("draftEditHint")}</span>
        <Button size="sm" variant="outline" onClick={() => setEditing(true)}>
          {t("editDraft")}
        </Button>
      </Card>
    );
  }

  return (
    <Card className="border-s-4 border-primary p-5">
      <form onSubmit={handleSave} className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-h2 text-foreground">{t("editDraftTitle")}</h2>
          <div className="flex items-center gap-2">
            <Button size="sm" variant="ghost" onClick={() => setEditing(false)}>
              {t("cancel")}
            </Button>
            <Button size="sm" type="submit" disabled={replaceMutation.isPending}>
              {replaceMutation.isPending ? t("savingDraft") : t("saveDraft")}
            </Button>
          </div>
        </div>

        <div className="grid gap-3 sm:grid-cols-4">
          <Field id="draft-terms" label={t("paymentTerms")}>
            <Input
              id="draft-terms"
              value={paymentTermsCode}
              onChange={(e) => setPaymentTermsCode(e.target.value)}
            />
          </Field>
          <Field id="draft-credit" label={t("creditDays")}>
            <Input
              id="draft-credit"
              type="number"
              className="num"
              value={creditDays}
              onChange={(e) => setCreditDays(e.target.value)}
            />
          </Field>
          <Field id="draft-discount" label={t("headerDiscount")}>
            <Input
              id="draft-discount"
              type="number"
              step="any"
              className="num"
              value={headerDiscountAmount}
              onChange={(e) => setHeaderDiscountAmount(e.target.value)}
            />
          </Field>
          <Field id="draft-transport" label={t("transportAmount")}>
            <Input
              id="draft-transport"
              type="number"
              step="any"
              className="num"
              value={transportAmount}
              onChange={(e) => setTransportAmount(e.target.value)}
            />
          </Field>
        </div>

        <div className="space-y-3">
          {version.lines.map((line, idx) => {
            const draft = lineDrafts[idx] ?? {
              description: line.description,
              quantity: String(line.quantity),
              unitPrice: String(line.unitPrice),
              discountPct: String(line.discountPct),
              vatRatePct: String(line.vatRatePct),
            };
            const updateDraft = (patch: Partial<LineDraft>) => {
              setLineDrafts((prev) =>
                prev.map((item, i) => (i === idx ? { ...item, ...patch } : item)),
              );
            };
            return (
              <div
                key={line.id}
                className="grid gap-2 rounded-md border border-border p-3 sm:grid-cols-5"
              >
                <Field id={`draft-line-desc-${line.id}`} label={t("description")}>
                  <Input
                    id={`draft-line-desc-${line.id}`}
                    value={draft.description}
                    onChange={(e) => updateDraft({ description: e.target.value })}
                  />
                </Field>
                <Field id={`draft-line-qty-${line.id}`} label={t("quantity")}>
                  <Input
                    id={`draft-line-qty-${line.id}`}
                    type="number"
                    step="any"
                    className="num"
                    value={draft.quantity}
                    onChange={(e) => updateDraft({ quantity: e.target.value })}
                  />
                </Field>
                <Field id={`draft-line-price-${line.id}`} label={t("unitPrice")}>
                  <Input
                    id={`draft-line-price-${line.id}`}
                    type="number"
                    step="any"
                    className="num"
                    value={draft.unitPrice}
                    onChange={(e) => updateDraft({ unitPrice: e.target.value })}
                  />
                </Field>
                <Field id={`draft-line-disc-${line.id}`} label={t("discountPct")}>
                  <Input
                    id={`draft-line-disc-${line.id}`}
                    type="number"
                    step="any"
                    className="num"
                    value={draft.discountPct}
                    onChange={(e) => updateDraft({ discountPct: e.target.value })}
                  />
                </Field>
                <Field id={`draft-line-vat-${line.id}`} label={t("vatRatePct")}>
                  <Input
                    id={`draft-line-vat-${line.id}`}
                    type="number"
                    step="any"
                    className="num"
                    value={draft.vatRatePct}
                    onChange={(e) => updateDraft({ vatRatePct: e.target.value })}
                  />
                </Field>
              </div>
            );
          })}
        </div>
      </form>
    </Card>
  );
}
