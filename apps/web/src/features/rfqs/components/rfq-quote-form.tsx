"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import type { CaptureRfqQuoteBody, RfqDetails, RfqQuote } from "../api";
import {
  QUOTE_CHANNELS,
  QUOTE_SPEC_MATCHES,
  channelLabelKey,
  defaultQuoteDraft,
  hasQuoteErrors,
  quoteDraftFromQuote,
  specMatchLabelKey,
  validateQuoteDraft,
  type QuoteChannel,
  type QuoteDraft,
  type QuoteSpecMatch,
} from "../model";

interface RfqQuoteFormProps {
  rfq: RfqDetails;
  supplierId: string;
  supplierLabel: string;
  existingQuote?: RfqQuote;
  isPending: boolean;
  errorMessage: string | null;
  onCancel: () => void;
  onSubmit: (body: CaptureRfqQuoteBody) => void;
}

export function RfqQuoteForm({
  rfq,
  supplierLabel,
  existingQuote,
  isPending,
  errorMessage,
  onCancel,
  onSubmit,
}: RfqQuoteFormProps) {
  const t = useTranslations("rfqs");
  const tCommon = useTranslations("common");

  const [draft, setDraft] = useState<QuoteDraft>(() =>
    existingQuote ? quoteDraftFromQuote(rfq, existingQuote) : defaultQuoteDraft(rfq),
  );
  const [submitted, setSubmitted] = useState(false);

  const validation = validateQuoteDraft(draft);

  const updateLine = (index: number, patch: Partial<QuoteDraft["lines"][number]>) => {
    setDraft((prev) => ({
      ...prev,
      lines: prev.lines.map((line, i) => (i === index ? { ...line, ...patch } : line)),
    }));
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);
    if (hasQuoteErrors(validation)) return;

    onSubmit({
      supplierQuoteReference: draft.supplierQuoteReference.trim() || null,
      channel: draft.channel,
      currency: draft.currency.trim().toUpperCase(),
      fxRate: Number(draft.fxRate),
      receivedOn: draft.receivedOn,
      validUntil: draft.validUntil.trim() || null,
      creditDays: Number(draft.creditDays),
      advancePct: Number(draft.advancePct),
      transportAmount: Number(draft.transportAmount),
      otherChargesAmount: Number(draft.otherChargesAmount),
      discountAmount: Number(draft.discountAmount),
      minimumOrderAmount: Number(draft.minimumOrderAmount),
      vatIncluded: draft.vatIncluded,
      detail: draft.detail.trim() || null,
      fileId: null,
      lines: draft.lines.map((line) => ({
        rfqLineId: line.rfqLineId,
        quantity: Number(line.quantity),
        unitPrice: Number(line.unitPrice),
        discountPct: Number(line.discountPct),
        vatRatePct: Number(line.vatRatePct),
        specMatch: line.specMatch,
        leadTimeDays: Number(line.leadTimeDays),
      })),
    });
  };

  return (
    <Card className="space-y-4 border-primary/40 p-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <Overline>
            {existingQuote ? t("reviseQuoteTitle") : t("captureQuoteTitle")}
          </Overline>
          <p className="text-ui font-medium text-foreground">{supplierLabel}</p>
        </div>
        <Button type="button" variant="ghost" size="sm" onClick={onCancel}>
          {tCommon("cancel")}
        </Button>
      </div>

      {errorMessage ? (
        <div className="flex items-start gap-2 rounded-md border-s-4 border-danger-700 bg-danger-50 p-3 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span role="alert">{errorMessage}</span>
        </div>
      ) : null}

      <form onSubmit={handleSubmit} className="space-y-4">
        <div className="grid gap-3 sm:grid-cols-3">
          <Field label={t("supplierQuoteRef")} id="q-ref">
            <Input
              id="q-ref"
              value={draft.supplierQuoteReference}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, supplierQuoteReference: e.target.value }))
              }
            />
          </Field>

          <Field label={t("channel")} id="q-channel">
            <Select
              id="q-channel"
              value={draft.channel}
              onChange={(e) =>
                setDraft((prev) => ({
                  ...prev,
                  channel: e.target.value as QuoteChannel,
                }))
              }
            >
              {QUOTE_CHANNELS.map((ch) => (
                <option key={ch} value={ch}>
                  {t(channelLabelKey(ch))}
                </option>
              ))}
            </Select>
          </Field>

          <Field
            label={t("currency")}
            id="q-currency"
            error={
              submitted && validation.header.currency
                ? t(validation.header.currency)
                : undefined
            }
          >
            <Input
              id="q-currency"
              value={draft.currency}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, currency: e.target.value.toUpperCase() }))
              }
              maxLength={3}
            />
          </Field>

          <Field
            label={t("fxRate")}
            id="q-fx"
            error={
              submitted && validation.header.fxRate
                ? t(validation.header.fxRate)
                : undefined
            }
          >
            <Input
              id="q-fx"
              type="number"
              step="any"
              value={draft.fxRate}
              onChange={(e) => setDraft((prev) => ({ ...prev, fxRate: e.target.value }))}
            />
          </Field>

          <Field
            label={t("receivedOn")}
            id="q-received"
            error={
              submitted && validation.header.receivedOn
                ? t(validation.header.receivedOn)
                : undefined
            }
          >
            <Input
              id="q-received"
              type="date"
              value={draft.receivedOn}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, receivedOn: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("validUntil")}
            id="q-valid"
            error={
              submitted && validation.header.validUntil
                ? t(validation.header.validUntil)
                : undefined
            }
          >
            <Input
              id="q-valid"
              type="date"
              value={draft.validUntil}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, validUntil: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("creditDays")}
            id="q-credit"
            error={
              submitted && validation.header.creditDays
                ? t(validation.header.creditDays)
                : undefined
            }
          >
            <Input
              id="q-credit"
              type="number"
              value={draft.creditDays}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, creditDays: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("advancePct")}
            id="q-advance"
            error={
              submitted && validation.header.advancePct
                ? t(validation.header.advancePct)
                : undefined
            }
          >
            <Input
              id="q-advance"
              type="number"
              step="any"
              value={draft.advancePct}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, advancePct: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("transportAmount")}
            id="q-transport"
            error={
              submitted && validation.header.transportAmount
                ? t(validation.header.transportAmount)
                : undefined
            }
          >
            <Input
              id="q-transport"
              type="number"
              step="any"
              value={draft.transportAmount}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, transportAmount: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("otherChargesAmount")}
            id="q-other"
            error={
              submitted && validation.header.otherChargesAmount
                ? t(validation.header.otherChargesAmount)
                : undefined
            }
          >
            <Input
              id="q-other"
              type="number"
              step="any"
              value={draft.otherChargesAmount}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, otherChargesAmount: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("discountAmount")}
            id="q-discount"
            error={
              submitted && validation.header.discountAmount
                ? t(validation.header.discountAmount)
                : undefined
            }
          >
            <Input
              id="q-discount"
              type="number"
              step="any"
              value={draft.discountAmount}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, discountAmount: e.target.value }))
              }
            />
          </Field>

          <Field
            label={t("minimumOrderAmount")}
            id="q-min"
            error={
              submitted && validation.header.minimumOrderAmount
                ? t(validation.header.minimumOrderAmount)
                : undefined
            }
          >
            <Input
              id="q-min"
              type="number"
              step="any"
              value={draft.minimumOrderAmount}
              onChange={(e) =>
                setDraft((prev) => ({ ...prev, minimumOrderAmount: e.target.value }))
              }
            />
          </Field>
        </div>

        <label className="flex items-center gap-2 text-ui text-foreground">
          <input
            type="checkbox"
            checked={draft.vatIncluded}
            onChange={(e) =>
              setDraft((prev) => ({ ...prev, vatIncluded: e.target.checked }))
            }
          />
          {t("vatIncluded")}
        </label>

        <div className="space-y-2">
          <Overline>{t("quoteLines")}</Overline>
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-start text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th className="px-2 py-2 text-start font-medium">{t("lineDescription")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("lineQuantity")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("unitPrice")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("discountPct")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("vatRatePct")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("specMatch")}</th>
                  <th className="px-2 py-2 text-start font-medium">{t("leadTimeDays")}</th>
                </tr>
              </thead>
              <tbody>
                {draft.lines.map((line, index) => {
                  const rfqLine = rfq.lines.find((l) => l.id === line.rfqLineId);
                  const lineErr = submitted ? validation.lines[index] : undefined;
                  return (
                    <tr key={line.rfqLineId} className="border-b border-border/60 last:border-0">
                      <td className="px-2 py-2 text-foreground">
                        {rfqLine?.description ?? line.rfqLineId}
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-24"
                          type="number"
                          step="any"
                          value={line.quantity}
                          onChange={(e) => updateLine(index, { quantity: e.target.value })}
                        />
                        {lineErr?.quantity ? (
                          <p className="text-caption text-danger-700">{t(lineErr.quantity)}</p>
                        ) : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-28"
                          type="number"
                          step="any"
                          value={line.unitPrice}
                          onChange={(e) => updateLine(index, { unitPrice: e.target.value })}
                        />
                        {lineErr?.unitPrice ? (
                          <p className="text-caption text-danger-700">{t(lineErr.unitPrice)}</p>
                        ) : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-20"
                          type="number"
                          step="any"
                          value={line.discountPct}
                          onChange={(e) => updateLine(index, { discountPct: e.target.value })}
                        />
                        {lineErr?.discountPct ? (
                          <p className="text-caption text-danger-700">{t(lineErr.discountPct)}</p>
                        ) : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-20"
                          type="number"
                          step="any"
                          value={line.vatRatePct}
                          onChange={(e) => updateLine(index, { vatRatePct: e.target.value })}
                        />
                        {lineErr?.vatRatePct ? (
                          <p className="text-caption text-danger-700">{t(lineErr.vatRatePct)}</p>
                        ) : null}
                      </td>
                      <td className="px-2 py-2">
                        <Select
                          className="h-8 w-32"
                          value={line.specMatch}
                          onChange={(e) =>
                            updateLine(index, {
                              specMatch: e.target.value as QuoteSpecMatch,
                            })
                          }
                        >
                          {QUOTE_SPEC_MATCHES.map((m) => (
                            <option key={m} value={m}>
                              {t(specMatchLabelKey(m))}
                            </option>
                          ))}
                        </Select>
                      </td>
                      <td className="px-2 py-2">
                        <Input
                          className="num h-8 w-20"
                          type="number"
                          value={line.leadTimeDays}
                          onChange={(e) =>
                            updateLine(index, { leadTimeDays: e.target.value })
                          }
                        />
                        {lineErr?.leadTimeDays ? (
                          <p className="text-caption text-danger-700">
                            {t(lineErr.leadTimeDays)}
                          </p>
                        ) : null}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>

        <Field label={t("quoteNotes")} id="q-detail">
          <Textarea
            id="q-detail"
            rows={2}
            value={draft.detail}
            onChange={(e) => setDraft((prev) => ({ ...prev, detail: e.target.value }))}
          />
        </Field>

        <div className="flex justify-end gap-2">
          <Button type="button" variant="outline" onClick={onCancel}>
            {tCommon("cancel")}
          </Button>
          <Button type="submit" disabled={isPending}>
            {isPending ? t("saving") : t("saveQuote")}
          </Button>
        </div>
      </form>
    </Card>
  );
}
