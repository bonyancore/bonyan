"use client";

import { useForm, useFieldArray } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useTranslations } from "next-intl";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Checkbox, Field, Input, Select, Textarea } from "@/components/ui/field";
import type { CaptureRfqQuoteBody, RfqDetails, RfqQuote } from "../api";
import { quoteSchema } from "../form-schemas";
import {
  QUOTE_CHANNELS,
  QUOTE_SPEC_MATCHES,
  channelLabelKey,
  defaultQuoteDraft,
  quoteDraftFromQuote,
  specMatchLabelKey,
  type QuoteDraft,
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

  const defaultDraft = existingQuote ? quoteDraftFromQuote(rfq, existingQuote) : defaultQuoteDraft(rfq);

  const schema = quoteSchema(t);

  const {
    register,
    control,
    handleSubmit,
    formState: { errors, isSubmitted, dirtyFields },
    setValue,
    watch,
  } = useForm<QuoteDraft>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: defaultDraft,
    mode: "onChange",
  });

  const { fields } = useFieldArray({ control, name: "lines" });

  // eslint-disable-next-line react-hooks/incompatible-library
  const vatIncludedValue = watch("vatIncluded");

  const submit = (data: QuoteDraft) => {
    onSubmit({
      supplierQuoteReference: data.supplierQuoteReference.trim() || null,
      channel: data.channel,
      currency: data.currency.trim().toUpperCase(),
      fxRate: Number(data.fxRate),
      receivedOn: data.receivedOn,
      validUntil: data.validUntil.trim() || null,
      creditDays: Number(data.creditDays),
      advancePct: Number(data.advancePct),
      transportAmount: Number(data.transportAmount),
      otherChargesAmount: Number(data.otherChargesAmount),
      discountAmount: Number(data.discountAmount),
      minimumOrderAmount: Number(data.minimumOrderAmount),
      vatIncluded: data.vatIncluded,
      detail: data.detail.trim() || null,
      fileId: null,
      lines: data.lines.map((line) => ({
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

  const headerError = (field: keyof QuoteDraft) => {
    if (!isSubmitted && !dirtyFields[field as keyof typeof dirtyFields]) return undefined;
    const message = errors[field]?.message;
    return typeof message === "string" ? message : undefined;
  };

  const lineError = (index: number, field: string) => {
    const dirtyLine = dirtyFields.lines as unknown as
      | Array<Record<string, boolean> | undefined>
      | undefined;
    if (!isSubmitted && !dirtyLine?.[index]?.[field]) return undefined;
    const msg = (errors.lines as unknown as Array<Record<string, { message?: string }>>)?.[index]?.[field]?.message;
    return msg;
  };

  return (
    <Card className="space-y-4 border-primary/40 p-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <Overline>{existingQuote ? t("reviseQuoteTitle") : t("captureQuoteTitle")}</Overline>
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

      <form onSubmit={handleSubmit(submit)} className="space-y-4">
        <div className="grid gap-3 sm:grid-cols-3">
          <Field label={t("supplierQuoteRef")} id="q-ref">
            <Input id="q-ref" {...register("supplierQuoteReference")} />
          </Field>

          <Field label={t("channel")} id="q-channel">
            <Select id="q-channel" {...register("channel")}>
              {QUOTE_CHANNELS.map((ch) => (
                <option key={ch} value={ch}>
                  {t(channelLabelKey(ch))}
                </option>
              ))}
            </Select>
          </Field>

          <Field label={t("currency")} id="q-currency" error={headerError("currency")}>
            <Input id="q-currency" maxLength={3} {...register("currency", { onChange: (e) => setValue("currency", e.target.value.toUpperCase()) })} />
          </Field>

          <Field label={t("fxRate")} id="q-fx" error={headerError("fxRate")}>
            <Input id="q-fx" type="number" step="any" {...register("fxRate")} />
          </Field>

          <Field label={t("receivedOn")} id="q-received" error={headerError("receivedOn")}>
            <Input id="q-received" type="date" {...register("receivedOn")} />
          </Field>

          <Field label={t("validUntil")} id="q-valid" error={headerError("validUntil")}>
            <Input id="q-valid" type="date" {...register("validUntil")} />
          </Field>

          <Field label={t("creditDays")} id="q-credit" error={headerError("creditDays")}>
            <Input id="q-credit" type="number" {...register("creditDays")} />
          </Field>

          <Field label={t("advancePct")} id="q-advance" error={headerError("advancePct")}>
            <Input id="q-advance" type="number" step="any" {...register("advancePct")} />
          </Field>

          <Field label={t("transportAmount")} id="q-transport" error={headerError("transportAmount")}>
            <Input id="q-transport" type="number" step="any" {...register("transportAmount")} />
          </Field>

          <Field label={t("otherChargesAmount")} id="q-other" error={headerError("otherChargesAmount")}>
            <Input id="q-other" type="number" step="any" {...register("otherChargesAmount")} />
          </Field>

          <Field label={t("discountAmount")} id="q-discount" error={headerError("discountAmount")}>
            <Input id="q-discount" type="number" step="any" {...register("discountAmount")} />
          </Field>

          <Field label={t("minimumOrderAmount")} id="q-min" error={headerError("minimumOrderAmount")}>
            <Input id="q-min" type="number" step="any" {...register("minimumOrderAmount")} />
          </Field>
        </div>

        <label className="flex items-center gap-2 text-ui text-foreground">
          <Checkbox checked={vatIncludedValue} onCheckedChange={(checked) => setValue("vatIncluded", checked)} />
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
                {fields.map((field, index) => {
                  const rfqLine = rfq.lines.find((l) => l.id === field.rfqLineId);
                  return (
                    <tr key={field.id} className="border-b border-border/60 last:border-0">
                      <td className="px-2 py-2 text-foreground">
                        {rfqLine?.description ?? field.rfqLineId}
                      </td>
                      <td className="px-2 py-2">
                        <Input className="num h-8 w-24" type="number" step="any" {...register(`lines.${index}.quantity`)} />
                        {lineError(index, "quantity") ? <p className="text-caption text-danger-700">{lineError(index, "quantity")}</p> : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input className="num h-8 w-28" type="number" step="any" {...register(`lines.${index}.unitPrice`)} />
                        {lineError(index, "unitPrice") ? <p className="text-caption text-danger-700">{lineError(index, "unitPrice")}</p> : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input className="num h-8 w-20" type="number" step="any" {...register(`lines.${index}.discountPct`)} />
                        {lineError(index, "discountPct") ? <p className="text-caption text-danger-700">{lineError(index, "discountPct")}</p> : null}
                      </td>
                      <td className="px-2 py-2">
                        <Input className="num h-8 w-20" type="number" step="any" {...register(`lines.${index}.vatRatePct`)} />
                        {lineError(index, "vatRatePct") ? <p className="text-caption text-danger-700">{lineError(index, "vatRatePct")}</p> : null}
                      </td>
                      <td className="px-2 py-2">
                        <Select className="h-8 w-32" {...register(`lines.${index}.specMatch`)}>
                          {QUOTE_SPEC_MATCHES.map((m) => (
                            <option key={m} value={m}>
                              {t(specMatchLabelKey(m))}
                            </option>
                          ))}
                        </Select>
                      </td>
                      <td className="px-2 py-2">
                        <Input className="num h-8 w-20" type="number" {...register(`lines.${index}.leadTimeDays`)} />
                        {lineError(index, "leadTimeDays") ? <p className="text-caption text-danger-700">{lineError(index, "leadTimeDays")}</p> : null}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>

        <Field label={t("quoteNotes")} id="q-detail">
          <Textarea id="q-detail" rows={2} {...register("detail")} />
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
